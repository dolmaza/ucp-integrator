using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.UnitTests.Ap2;

/// <summary>
/// Builds AP2 v0.2 checkout mandates the way the AP2 SDK lays them out: a root SD-JWT whose mandate is the one
/// disclosed element of <c>delegate_payload</c>, then KB-SD-JWT hops bound by <c>sd_hash</c>, joined by <c>~~</c>.
/// </summary>
internal static class Mandates
{
    public const long Issued = 1767225600; // 2026-01-01T00:00:00Z
    public const long Far = 4102444800; // 2100-01-01T00:00:00Z

    public static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(Issued + 100);

    public static string Hash(string value) => Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(value)));

    public static string Disclosure(params JsonNode?[] parts) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(new JsonArray([JsonValue.Create(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16))), .. parts]).ToJsonString()));

    /// <summary>A closed checkout mandate; <c>checkout_jwt</c> is itself selectively disclosed, as the AP2 schema marks it.</summary>
    public static (JsonObject Content, List<string> Disclosures) Closed(string checkoutJwt, string? checkoutHash = null, long exp = Far)
    {
        var disclosure = Disclosure(JsonValue.Create("checkout_jwt"), JsonValue.Create(checkoutJwt));
        return (new JsonObject
        {
            ["vct"] = "mandate.checkout.1",
            ["_sd"] = new JsonArray(Hash(disclosure)),
            ["checkout_hash"] = checkoutHash ?? Hash(checkoutJwt),
            ["iat"] = Issued,
            ["exp"] = exp,
        }, [disclosure]);
    }

    public static (JsonObject Content, List<string> Disclosures) Open(JsonObject agentKey, JsonArray? constraints = null, long exp = Far) =>
        (new JsonObject
        {
            ["vct"] = "mandate.checkout.open.1",
            ["constraints"] = constraints ?? [],
            ["cnf"] = new JsonObject { ["jwk"] = agentKey.DeepClone() },
            ["iat"] = Issued,
            ["exp"] = exp,
        }, []);

    /// <summary>The root SD-JWT, signed by the platform's profile key: <c>jwt~disclosures~</c>.</summary>
    /// <param name="cnfBesideThePayload">A <c>cnf</c> put next to <c>delegate_payload</c> rather than in the mandate, where it does not count.</param>
    public static string Root(MandateKey platform, (JsonObject Content, List<string> Disclosures) mandate, JsonObject? cnfBesideThePayload = null) =>
        Token(
            platform, new JsonObject { ["alg"] = "ES256", ["typ"] = "dc+sd-jwt", ["kid"] = platform.KeyId }, mandate,
            cnfBesideThePayload is null ? [] : new JsonObject { ["cnf"] = new JsonObject { ["jwk"] = cnfBesideThePayload.DeepClone() } });

    /// <summary>A KB-SD-JWT hop over <paramref name="previous"/>, signed by the key the previous hop confirmed.</summary>
    public static string Hop(
        MandateKey holder, string previous, (JsonObject Content, List<string> Disclosures) mandate, bool terminal = true, bool issuerJwtHash = false,
        string? aud = "https://shop.test", string? nonce = "n-1", JsonObject? cnfBesideThePayload = null)
    {
        var binding = issuerJwtHash
            ? new JsonObject { ["issuer_jwt_hash"] = Hash(previous[..previous.IndexOf('~', StringComparison.Ordinal)]) }
            : new JsonObject { ["sd_hash"] = Hash(previous) };
        binding["iat"] = Issued;
        if (aud is not null)
        {
            binding["aud"] = aud;
        }

        if (nonce is not null)
        {
            binding["nonce"] = nonce;
        }

        if (cnfBesideThePayload is not null)
        {
            binding["cnf"] = new JsonObject { ["jwk"] = cnfBesideThePayload.DeepClone() };
        }

        return Token(holder, new JsonObject { ["alg"] = "ES256", ["typ"] = terminal ? "kb+sd-jwt" : "kb+sd-jwt+kb" }, mandate, binding);
    }

    /// <summary>A Key Binding JWT (RFC 9901 §4.3) over <paramref name="token"/>, appended to it.</summary>
    public static string WithKeyBinding(string token, MandateKey holder, string? aud = "https://shop.test", string? nonce = "n-1")
    {
        var payload = new JsonObject { ["iat"] = Issued, ["sd_hash"] = Hash(token) };
        if (aud is not null)
        {
            payload["aud"] = aud;
        }

        if (nonce is not null)
        {
            payload["nonce"] = nonce;
        }

        return token + holder.Jws(new JsonObject { ["alg"] = "ES256", ["typ"] = "kb+jwt" }, payload);
    }

    /// <summary>Joins tokens as the AP2 SDK does: each but the last loses its trailing <c>~</c>.</summary>
    public static string Chain(params string[] tokens) =>
        string.Join("~~", tokens.Select((t, i) => i < tokens.Length - 1 && t.EndsWith('~') ? t[..^1] : t));

    private static string Token(MandateKey key, JsonObject header, (JsonObject Content, List<string> Disclosures) mandate, JsonObject claims)
    {
        var item = Disclosure(mandate.Content);
        var payload = new JsonObject
        {
            ["delegate_payload"] = new JsonArray(new JsonObject { ["..."] = Hash(item) }),
            ["_sd_alg"] = "sha-256",
        };
        foreach (var (name, value) in claims)
        {
            payload[name] = value?.DeepClone();
        }

        return key.Jws(header, payload) + "~" + string.Join("~", [item, .. mandate.Disclosures]) + "~";
    }
}
