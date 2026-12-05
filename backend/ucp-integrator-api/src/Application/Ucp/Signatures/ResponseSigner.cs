using System.Text;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Ucp.Http;

namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>
/// Signs UCP responses with the active key (signatures.md, REST Response Signing): <c>@status</c>,
/// <c>content-digest</c> and <c>content-type</c>, with <c>created</c> and <c>keyid</c>.
/// </summary>
public sealed class ResponseSigner(ISigningKeyProvider keys, TimeProvider clock)
{
    public const string Label = "sig1";

    /// <returns>Null while no key is active; the response then goes out unsigned.</returns>
    public async Task<SignedResponseHeaders?> SignAsync(int status, string contentType, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        if (await keys.GetActiveAsync(cancellationToken) is not { } key)
        {
            return null;
        }

        var digest = ContentDigest.Compute(body.Span);
        var parameters = new OrderedDictionary<string, object>(StringComparer.Ordinal)
        {
            ["created"] = clock.GetUtcNow().ToUnixTimeSeconds(),
            ["keyid"] = key.KeyId,
        };
        var input = new SfItem(
            new List<SfItem> { new("@status"), new("content-digest"), new("content-type") }.AsReadOnly(),
            parameters);
        var message = new HttpMessageView
        {
            Status = status,
            Headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["content-digest"] = [digest],
                ["content-type"] = [contentType],
            },
            Body = body,
        };

        if (!SignatureBase.TryBuild(message, input, out var signatureBase, out var failure))
        {
            throw new InvalidOperationException("The response signature base could not be built: " + failure);
        }

        var signature = key.Sign(Encoding.ASCII.GetBytes(signatureBase));
        return new SignedResponseHeaders(
            digest,
            $"{Label}={StructuredFields.Serialize(input)}",
            $"{Label}=:{Convert.ToBase64String(signature)}:");
    }
}
