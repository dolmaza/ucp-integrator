using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Infrastructure.Security.Signatures;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Security;

public sealed class JwkSignatureVerifierTests
{
    private static readonly byte[] Data = "\"@method\": POST\n\"@signature-params\": (\"@method\")"u8.ToArray();
    private readonly JwkSignatureVerifier _verifier = new();

    [Theory]
    [InlineData("P-256", 256)]
    [InlineData("P-384", 384)]
    public void Ecdsa_VerifiesRawRAndS_NotDer(string curve, int bits)
    {
        using var key = ECDsa.Create(bits == 256 ? ECCurve.NamedCurves.nistP256 : ECCurve.NamedCurves.nistP384);
        var hash = bits == 256 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA384;
        var jwk = EcJwk(key, curve);

        _verifier.Verify(jwk, Data, key.SignData(Data, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)).Should().Be(JwkVerification.Valid);
        _verifier.Verify(jwk, Data, key.SignData(Data, hash, DSASignatureFormat.Rfc3279DerSequence)).Should().Be(JwkVerification.Invalid);
        _verifier.Verify(jwk, "other"u8, key.SignData(Data, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)).Should().Be(JwkVerification.Invalid);
    }

    [Fact]
    public void Ed25519_Verifies()
    {
        var generator = new Ed25519KeyPairGenerator();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var pair = generator.GenerateKeyPair();
        var signer = new Ed25519Signer();
        signer.Init(true, pair.Private);
        signer.BlockUpdate(Data, 0, Data.Length);
        var signature = signer.GenerateSignature();
        var jwk = new JsonObject
        {
            ["kty"] = "OKP",
            ["crv"] = "Ed25519",
            ["x"] = Base64Url.EncodeToString(((Ed25519PublicKeyParameters)pair.Public).GetEncoded()),
        };

        _verifier.Verify(jwk, Data, signature).Should().Be(JwkVerification.Valid);
        signature[0] ^= 1;
        _verifier.Verify(jwk, Data, signature).Should().Be(JwkVerification.Invalid);
    }

    [Fact]
    public void UnknownOrMismatchedAlgorithms_AreUnsupported()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var mismatched = EcJwk(key, "P-256");
        mismatched["alg"] = "ES384";

        _verifier.Verify(mismatched, Data, new byte[64]).Should().Be(JwkVerification.Unsupported);
        _verifier.Verify(new JsonObject { ["kty"] = "RSA", ["n"] = "AQAB", ["e"] = "AQAB" }, Data, new byte[256]).Should().Be(JwkVerification.Unsupported);
    }

    [Fact]
    public void APointOffTheCurve_IsInvalid()
    {
        var jwk = new JsonObject { ["kty"] = "EC", ["crv"] = "P-256", ["x"] = Base64Url.EncodeToString(new byte[32]), ["y"] = Base64Url.EncodeToString(new byte[32]) };

        _verifier.Verify(jwk, Data, new byte[64]).Should().Be(JwkVerification.Invalid);
    }

    private static JsonObject EcJwk(ECDsa key, string curve)
    {
        var point = key.ExportParameters(false).Q;
        return new JsonObject { ["kty"] = "EC", ["crv"] = curve, ["x"] = Base64Url.EncodeToString(point.X), ["y"] = Base64Url.EncodeToString(point.Y) };
    }
}
