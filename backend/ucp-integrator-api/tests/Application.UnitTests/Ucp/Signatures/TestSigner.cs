using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Ucp.Http;
using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Application.UnitTests.Ucp.Signatures;

/// <summary>An agent's P-256 key that signs requests the way UCP asks, for the verifier to check.</summary>
internal sealed class TestSigner : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public TestSigner(string? keyId = null)
    {
        var point = _key.ExportParameters(false).Q;
        Jwk = new JsonObject
        {
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["x"] = Base64Url.EncodeToString(point.X),
            ["y"] = Base64Url.EncodeToString(point.Y),
        };
        KeyId = keyId ?? JwkThumbprint.Compute(Jwk)!;
        Jwk["kid"] = KeyId;
    }

    public string KeyId { get; }

    public JsonObject Jwk { get; }

    /// <summary>Signs <paramref name="request"/> over <paramref name="components"/> and returns it with the two headers added.</summary>
    public HttpMessageView Sign(HttpMessageView request, IEnumerable<string> components, Action<OrderedDictionary<string, object>>? parameters = null, string label = "sig1")
    {
        var values = new OrderedDictionary<string, object>(StringComparer.Ordinal)
        {
            ["created"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["keyid"] = KeyId,
        };
        parameters?.Invoke(values);
        var input = new SfItem(components.Select(c => ParseComponent(c)).ToList().AsReadOnly(), values);
        if (!SignatureBase.TryBuild(request, input, out var signatureBase, out var failure))
        {
            throw new InvalidOperationException(failure);
        }

        var signature = _key.SignData(Encoding.ASCII.GetBytes(signatureBase), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var headers = new Dictionary<string, IReadOnlyList<string>>(request.Headers, StringComparer.OrdinalIgnoreCase)
        {
            ["Signature-Input"] = [$"{label}={StructuredFields.Serialize(input)}"],
            ["Signature"] = [$"{label}=:{Convert.ToBase64String(signature)}:"],
        };
        return request with { Headers = headers };
    }

    public void Dispose() => _key.Dispose();

    private static SfItem ParseComponent(string component)
    {
        return StructuredFields.TryParseItem(component.StartsWith('"') ? component : $"\"{component}\"", out var item)
            ? item
            : throw new ArgumentException($"Not a component identifier: {component}", nameof(component));
    }
}
