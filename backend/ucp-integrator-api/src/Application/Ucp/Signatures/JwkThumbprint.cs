using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>RFC 7638 JWK SHA-256 thumbprints, base64url: the <c>kid</c> Web Bot Auth keys must carry.</summary>
public static class JwkThumbprint
{
    /// <returns>Null for a key type whose required members are unknown or missing.</returns>
    public static string? Compute(JsonObject jwk)
    {
        var kty = Text(jwk, "kty");
        string[]? members = kty switch
        {
            "EC" => ["crv", "kty", "x", "y"],
            "OKP" => ["crv", "kty", "x"],
            "RSA" => ["e", "kty", "n"],
            _ => null,
        };

        if (members is null || members.Any(m => Text(jwk, m) is null))
        {
            return null;
        }

        // Members in lexicographic order, no whitespace (RFC 7638 §3.3); the values are base64url or names, so no escaping is needed.
        var json = "{" + string.Join(',', members.Select(m => $"\"{m}\":\"{Text(jwk, m)}\"")) + "}";
        return Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    public static string Of(string crv, string x, string y) =>
        Compute(new JsonObject { ["kty"] = "EC", ["crv"] = crv, ["x"] = x, ["y"] = y })!;

    private static string? Text(JsonObject jwk, string name) =>
        jwk[name] is JsonValue value && value.TryGetValue<string>(out var text) && text.All(c => c is >= ' ' and <= '~' and not '"' and not '\\') ? text : null;
}
