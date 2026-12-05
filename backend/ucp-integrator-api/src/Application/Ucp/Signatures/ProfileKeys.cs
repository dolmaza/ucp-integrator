using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>Looks keys up in a profile's top-level <c>keys[]</c> JWK Set (overview, Identity Resolution Algorithm, step 4).</summary>
public static class ProfileKeys
{
    /// <summary>The verification key with this <c>kid</c>; keys marked for encryption or without <c>verify</c> are skipped.</summary>
    public static JsonObject? Find(JsonNode? profile, string keyId)
    {
        if (profile is not JsonObject root || root["keys"] is not JsonArray keys)
        {
            return null;
        }

        foreach (var key in keys.OfType<JsonObject>())
        {
            if (Text(key["kid"]) != keyId || Text(key["use"]) == "enc")
            {
                continue;
            }

            if (key["key_ops"] is JsonArray operations && !operations.Any(o => Text(o) == "verify"))
            {
                continue;
            }

            // A profile publishes public keys only; one carrying private members is not used (profile.json, jwk_public_key).
            if (key.ContainsKey("d") || key.ContainsKey("k"))
            {
                continue;
            }

            return key;
        }

        return null;
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
