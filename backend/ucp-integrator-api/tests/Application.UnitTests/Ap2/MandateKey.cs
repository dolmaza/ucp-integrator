using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.SigningKeys.Dtos;
using UcpIntegrator.Domain.SigningKeys;

namespace UcpIntegrator.Application.UnitTests.Ap2;

/// <summary>A P-256 key that signs compact JWS: a platform's, an agent's, or the business's own.</summary>
internal sealed class MandateKey : IDisposable, IActiveSigningKey
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public MandateKey(string keyId)
    {
        KeyId = keyId;
        var point = _key.ExportParameters(false).Q;
        PublicJwk = new JsonObject
        {
            ["kid"] = keyId,
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["x"] = Base64Url.EncodeToString(point.X),
            ["y"] = Base64Url.EncodeToString(point.Y),
            ["alg"] = "ES256",
        };
    }

    public string KeyId { get; }

    public JsonObject PublicJwk { get; }

    public SigningKeyDto Published(SigningKeyStatus status = SigningKeyStatus.Active) =>
        new(KeyId, "ES256", "P-256", (string)PublicJwk["x"]!, (string)PublicJwk["y"]!, status, DateTimeOffset.UnixEpoch, null, null, null);

    public byte[] Sign(ReadOnlySpan<byte> data) =>
        _key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

    /// <summary>A compact JWS of <paramref name="payload"/> under this key.</summary>
    public string Jws(JsonObject header, JsonObject payload)
    {
        var input = B64(header.ToJsonString()) + "." + B64(payload.ToJsonString());
        return input + "." + Base64Url.EncodeToString(Sign(Encoding.ASCII.GetBytes(input)));
    }

    public void Dispose() => _key.Dispose();

    public static string B64(string text) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));
}
