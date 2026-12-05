using System.Globalization;
using System.Text;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Ucp.Http;

namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>
/// Signs an order event the way order.md (Webhook Signature Verification) and signatures.md (REST Request Signing)
/// ask: an RFC 9421 signature with the business's key over <c>@method</c>, <c>@authority</c>, <c>@path</c>, the body's
/// <c>content-digest</c> and <c>content-type</c>, the <c>ucp-agent</c> naming the business profile, and the
/// <c>webhook-id</c> and <c>webhook-timestamp</c> that identify the event.
/// </summary>
public sealed class WebhookSigner(ISigningKeyProvider keys, TimeProvider clock)
{
    public const string ContentType = "application/json";

    /// <returns>Every header the delivery carries, or null while no key is active (a delivery is never sent unsigned).</returns>
    public async Task<IReadOnlyDictionary<string, string>?> SignAsync(
        Uri url, ReadOnlyMemory<byte> body, string businessProfileUrl, Guid webhookId, DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        if (await keys.GetActiveAsync(cancellationToken) is not { } key)
        {
            return null;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Content-Type"] = ContentType,
            [ContentDigest.HeaderName] = ContentDigest.Compute(body.Span),
            ["UCP-Agent"] = StructuredFields.SerializeDictionary(new Dictionary<string, SfItem>(StringComparer.Ordinal)
            {
                ["profile"] = new(businessProfileUrl),
            }),
            ["Webhook-Id"] = webhookId.ToString(),
            ["Webhook-Timestamp"] = occurredAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
        };

        var input = new SfItem(
            new List<SfItem>
            {
                new("@method"), new("@authority"), new("@path"), new("content-digest"), new("content-type"), new("ucp-agent"),
                new("webhook-id"), new("webhook-timestamp"),
            }.AsReadOnly(),
            new OrderedDictionary<string, object>(StringComparer.Ordinal)
            {
                ["created"] = clock.GetUtcNow().ToUnixTimeSeconds(),
                ["keyid"] = key.KeyId,
            });
        var message = new HttpMessageView
        {
            Method = "POST",
            Scheme = url.Scheme,
            Authority = url.Authority.ToLowerInvariant(),
            Path = url.AbsolutePath,
            Query = url.Query.Length > 1 ? url.Query[1..] : null,
            Headers = headers.ToDictionary(h => h.Key, IReadOnlyList<string> (h) => [h.Value], StringComparer.OrdinalIgnoreCase),
            Body = body,
        };

        if (!SignatureBase.TryBuild(message, input, out var signatureBase, out var failure))
        {
            throw new InvalidOperationException("The webhook signature base could not be built: " + failure);
        }

        var signature = key.Sign(Encoding.ASCII.GetBytes(signatureBase));
        headers["Signature-Input"] = $"{ResponseSigner.Label}={StructuredFields.Serialize(input)}";
        headers["Signature"] = $"{ResponseSigner.Label}=:{Convert.ToBase64String(signature)}:";
        return headers;
    }
}
