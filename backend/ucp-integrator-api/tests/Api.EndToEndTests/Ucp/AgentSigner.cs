using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ucp.Http;
using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>
/// An agent's P-256 key, as a client handler that signs each request the way UCP asks: a Content-Digest over the
/// body, then an RFC 9421 signature over the target, the body headers and the identity headers.
/// </summary>
public sealed class AgentSigner : DelegatingHandler
{
    private static readonly string[] SignedHeaders = ["content-digest", "content-type", "ucp-agent", "idempotency-key"];

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>
    /// The host the agent signs for: the gateway's public address (<c>Ucp:PublicBaseUrl</c> in the test host), which
    /// is what an agent calls, whatever address the test client reaches the server at.
    /// </summary>
    public string Authority { get; init; } = "agents.shop.test";

    public AgentSigner()
    {
        var point = _key.ExportParameters(false).Q;
        Jwk = new JsonObject
        {
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["x"] = Base64Url.EncodeToString(point.X),
            ["y"] = Base64Url.EncodeToString(point.Y),
        };
        KeyId = JwkThumbprint.Compute(Jwk)!;
        Jwk["kid"] = KeyId;
    }

    public string KeyId { get; set; }

    public JsonObject Jwk { get; }

    /// <summary>Signs without <c>created</c>, as UCP allows on its own signatures.</summary>
    public bool OmitCreated { get; set; }

    /// <summary>Changes the body after signing, as a tampering proxy would.</summary>
    public Func<byte[], byte[]>? TamperBody { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        if (request.Content is not null)
        {
            request.Content.Headers.Add(ContentDigest.HeaderName, ContentDigest.Compute(body));
        }

        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>()))
        {
            headers[name] = [string.Join(", ", values)];
        }

        var uri = request.RequestUri!;
        var view = new HttpMessageView
        {
            Method = request.Method.Method,
            Scheme = "https",
            Authority = Authority,
            Path = uri.AbsolutePath,
            Query = uri.Query.Length > 1 ? uri.Query[1..] : null,
            Headers = headers,
            Body = body,
        };

        List<string> components = ["@method", "@authority", "@path"];
        if (view.Query is not null)
        {
            components.Add("@query");
        }

        components.AddRange(SignedHeaders.Where(h => view.Header(h) is not null));
        var input = new SfItem(
            components.Select(c => new SfItem(c)).ToList().AsReadOnly(),
            OmitCreated
                ? new OrderedDictionary<string, object>(StringComparer.Ordinal) { ["keyid"] = KeyId }
                : new OrderedDictionary<string, object>(StringComparer.Ordinal) { ["created"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ["keyid"] = KeyId });
        if (!SignatureBase.TryBuild(view, input, out var signatureBase, out var failure))
        {
            throw new InvalidOperationException(failure);
        }

        var signature = _key.SignData(Encoding.ASCII.GetBytes(signatureBase), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        request.Headers.Add("Signature-Input", $"sig1={StructuredFields.Serialize(input)}");
        request.Headers.Add("Signature", $"sig1=:{Convert.ToBase64String(signature)}:");

        if (TamperBody is not null && request.Content is not null)
        {
            var tampered = new ByteArrayContent(TamperBody(body));
            foreach (var (name, values) in request.Content.Headers)
            {
                tampered.Headers.TryAddWithoutValidation(name, values);
            }

            tampered.Headers.ContentLength = null;
            request.Content = tampered;
        }

        return await base.SendAsync(request, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _key.Dispose();
        }

        base.Dispose(disposing);
    }
}
