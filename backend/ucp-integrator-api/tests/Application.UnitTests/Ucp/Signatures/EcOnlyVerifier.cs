using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Application.UnitTests.Ucp.Signatures;

/// <summary>P-256 only; other key types read as unsupported.</summary>
internal sealed class EcOnlyVerifier : IJwkSignatureVerifier
{
    public JwkVerification Verify(JsonObject jwk, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        if ((string?)jwk["crv"] != "P-256")
        {
            return JwkVerification.Unsupported;
        }

        using var key = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = Base64Url.DecodeFromChars((string)jwk["x"]!), Y = Base64Url.DecodeFromChars((string)jwk["y"]!) },
        });
        return key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
            ? JwkVerification.Valid
            : JwkVerification.Invalid;
    }
}
