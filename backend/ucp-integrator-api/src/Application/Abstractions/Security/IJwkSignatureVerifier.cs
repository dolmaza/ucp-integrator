using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>
/// Verifies a raw signature with a public JWK, the algorithm following from its <c>kty</c>/<c>crv</c>
/// (signatures.md, Signature Algorithms): ES256, ES384 and ES512 as fixed-width r||s, EdDSA over Ed25519.
/// </summary>
public interface IJwkSignatureVerifier
{
    JwkVerification Verify(JsonObject jwk, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature);
}
