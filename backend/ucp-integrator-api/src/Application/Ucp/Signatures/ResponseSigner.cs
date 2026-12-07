using System.Text;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Ucp.Http;

namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>
/// Signs UCP responses with the active key (signatures.md, REST Response Signing): <c>@status</c>,
/// <c>content-digest</c> and <c>content-type</c>, with <c>created</c> and <c>keyid</c>.
/// </summary>
/// <remarks>
/// The specification's three components say nothing about which request a response answers, so a signed response
/// could be shown as the answer to another request (security review M6). The response's <c>Request-Id</c> header,
/// which echoes the request's, is covered as well. An agent that sends a fresh Request-Id and compares it has a
/// response bound to its request. RFC 9421's <c>;req</c> components are not used: the specification's verifier is
/// given only the response, and could not rebuild them.
/// </remarks>
public sealed class ResponseSigner(ISigningKeyProvider keys, TimeProvider clock)
{
    public const string Label = "sig1";

    public const string RequestIdComponent = "request-id";

    /// <param name="requestId">The response's <c>Request-Id</c> header; covered when the response carries one.</param>
    /// <returns>Null while no key is active; the response then goes out unsigned.</returns>
    public async Task<SignedResponseHeaders?> SignAsync(
        int status, string contentType, ReadOnlyMemory<byte> body, string? requestId, CancellationToken cancellationToken)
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
        var components = new List<SfItem> { new("@status"), new("content-digest"), new("content-type") };
        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["content-digest"] = [digest],
            ["content-type"] = [contentType],
        };
        if (!string.IsNullOrEmpty(requestId))
        {
            components.Add(new(RequestIdComponent));
            headers[RequestIdComponent] = [requestId];
        }

        var input = new SfItem(components.AsReadOnly(), parameters);
        var message = new HttpMessageView
        {
            Status = status,
            Headers = headers,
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
