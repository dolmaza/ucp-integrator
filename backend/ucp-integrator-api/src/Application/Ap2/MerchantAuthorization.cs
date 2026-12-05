using System.Buffers.Text;
using System.Text;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Ucp.Profile;

namespace UcpIntegrator.Application.Ap2;

/// <summary>
/// The business's signature over a checkout (ap2-mandates.md, Business Authorization): a JWS with detached content,
/// <c>header..signature</c>, over the JCS form of the checkout without its <c>ap2</c> member, under the gateway's
/// active ES256 key. Attached, the same JWS is the merchant-signed checkout JWT that an AP2 closed checkout mandate
/// carries as <c>checkout_jwt</c>, so verifying one is verifying the other.
/// </summary>
public sealed class MerchantAuthorization(ISigningKeyProvider keys, ISigningKeyReadService published, IJwkSignatureVerifier signatures, TimeProvider clock)
{
    public const string Algorithm = "ES256";

    /// <returns>The detached JWS, or null while the gateway has no active signing key.</returns>
    public async Task<string?> SignAsync(JsonObject checkout, CancellationToken cancellationToken)
    {
        if (await keys.GetActiveAsync(cancellationToken) is not { } key)
        {
            return null;
        }

        var header = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(new JsonObject { ["alg"] = Algorithm, ["kid"] = key.KeyId }.ToJsonString()));
        var payload = Base64Url.EncodeToString(Jcs.Canonicalize(WithoutAp2(checkout)));
        var signature = key.Sign(Encoding.ASCII.GetBytes(header + "." + payload));
        return header + ".." + Base64Url.EncodeToString(signature);
    }

    /// <summary>
    /// Verifies that <paramref name="checkoutJwt"/> is this business's own signature over a checkout, with a key it
    /// still publishes, and returns that checkout.
    /// </summary>
    public async Task<(JsonObject? Checkout, Ap2Failure? Failure)> VerifyCheckoutJwtAsync(string checkoutJwt, CancellationToken cancellationToken)
    {
        if (CompactJws.Parse(checkoutJwt) is not { } jws || jws.Algorithm != Algorithm || jws.KeyId is not { } keyId)
        {
            return (null, Ap2Failure.MerchantAuthorization("The mandate's checkout is not a checkout this business signed."));
        }

        var now = clock.GetUtcNow();
        var key = (await published.ListAsync(cancellationToken)).FirstOrDefault(k => k.KeyId == keyId && k.IsPublishedAt(now));
        if (key is null || signatures.Verify(BusinessProfileBuilder.Jwk(key), jws.SigningInput, jws.Signature) != JwkVerification.Valid)
        {
            return (null, Ap2Failure.MerchantAuthorization("The business signature on the mandate's checkout does not verify."));
        }

        return jws.PayloadObject() is { } checkout
            ? (checkout, null)
            : (null, Ap2Failure.MerchantAuthorization("The mandate's checkout is not a JSON object."));
    }

    /// <summary>The attached form of a detached authorization over <paramref name="checkout"/>: the checkout JWT.</summary>
    public static string? Attach(string detached, JsonObject checkout)
    {
        var parts = detached.Split('.');
        return parts.Length == 3 && parts[1].Length == 0
            ? parts[0] + "." + Base64Url.EncodeToString(Jcs.Canonicalize(WithoutAp2(checkout))) + "." + parts[2]
            : null;
    }

    private static JsonObject WithoutAp2(JsonObject checkout)
    {
        var copy = (JsonObject)checkout.DeepClone();
        copy.Remove("ap2");
        return copy;
    }
}
