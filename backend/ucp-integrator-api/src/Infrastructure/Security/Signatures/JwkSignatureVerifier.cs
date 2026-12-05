using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Infrastructure.Security.Signatures;

/// <summary>
/// ES256, ES384 and ES512 (AP2 mandates) with the BCL, EdDSA (Ed25519) with BouncyCastle. ECDSA signatures are the fixed-width r||s of
/// RFC 9421 §3.3.1, never DER. A key whose <c>alg</c> disagrees with its curve is not used.
/// </summary>
internal sealed class JwkSignatureVerifier : IJwkSignatureVerifier
{
    private const int Ed25519SignatureBytes = 64;

    public JwkVerification Verify(JsonObject jwk, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        var kty = Text(jwk, "kty");
        var crv = Text(jwk, "crv");
        var alg = Text(jwk, "alg");
        return (kty, crv) switch
        {
            ("EC", "P-256") when alg is null or "ES256" => VerifyEc(jwk, ECCurve.NamedCurves.nistP256, 32, HashAlgorithmName.SHA256, data, signature),
            ("EC", "P-384") when alg is null or "ES384" => VerifyEc(jwk, ECCurve.NamedCurves.nistP384, 48, HashAlgorithmName.SHA384, data, signature),
            ("EC", "P-521") when alg is null or "ES512" => VerifyEc(jwk, ECCurve.NamedCurves.nistP521, 66, HashAlgorithmName.SHA512, data, signature),
            ("OKP", "Ed25519") when alg is null or "EdDSA" or "Ed25519" => VerifyEd25519(jwk, data, signature),
            _ => JwkVerification.Unsupported,
        };
    }

    private static JwkVerification VerifyEc(
        JsonObject jwk, ECCurve curve, int coordinateBytes, HashAlgorithmName hash, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        var x = Decode(Text(jwk, "x"));
        var y = Decode(Text(jwk, "y"));
        if (x?.Length != coordinateBytes || y?.Length != coordinateBytes || signature.Length != coordinateBytes * 2)
        {
            return JwkVerification.Invalid;
        }

        try
        {
            using var key = ECDsa.Create(new ECParameters { Curve = curve, Q = new ECPoint { X = x, Y = y } });
            return key.VerifyData(data, signature, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
                ? JwkVerification.Valid
                : JwkVerification.Invalid;
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
        {
            // Not a point on the curve; Windows reports that as an unsupported platform.
            return JwkVerification.Invalid;
        }
    }

    private static JwkVerification VerifyEd25519(JsonObject jwk, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        var x = Decode(Text(jwk, "x"));
        if (x?.Length != Ed25519PublicKeyParameters.KeySize || signature.Length != Ed25519SignatureBytes)
        {
            return JwkVerification.Invalid;
        }

        var verifier = new Ed25519Signer();
        verifier.Init(false, new Ed25519PublicKeyParameters(x));
        verifier.BlockUpdate(data);
        return verifier.VerifySignature(signature.ToArray()) ? JwkVerification.Valid : JwkVerification.Invalid;
    }

    private static string? Text(JsonObject jwk, string name) =>
        jwk[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static byte[]? Decode(string? base64Url)
    {
        if (base64Url is null)
        {
            return null;
        }

        try
        {
            return Base64Url.DecodeFromChars(base64Url);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
