using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Ap2;

/// <summary>
/// One SD-JWT of a mandate chain (RFC 9901): the issuer-signed JWT, its disclosures, and an optional trailing
/// Key Binding JWT. Parsing checks only the shape; signatures are the verifier's job.
/// </summary>
internal sealed record SdJwt(CompactJws Jwt, string IssuerJwt, IReadOnlyList<string> Disclosures, CompactJws? KeyBinding)
{
    /// <summary>The SD-JWT without a Key Binding JWT: <c>jwt~d1~…~dn~</c>, what <c>sd_hash</c> is computed over.</summary>
    public string Presentation => Disclosures.Count == 0 ? IssuerJwt + "~" : IssuerJwt + "~" + string.Join('~', Disclosures) + "~";

    /// <summary>The digest algorithm of the token's disclosures (<c>_sd_alg</c>), <c>sha-256</c> when absent.</summary>
    public string? DigestAlgorithm => Jwt.PayloadObject() is { } payload
        ? payload["_sd_alg"] is null ? "sha-256" : CompactJws.Text(payload, "_sd_alg")
        : null;

    public static SdJwt? Parse(string token)
    {
        if (token.Length == 0 || token[0] == '~' || !token.Contains('~', StringComparison.Ordinal))
        {
            return null;
        }

        var parts = token.Split('~');
        var disclosures = parts[1..^1];
        if (disclosures.Any(d => d.Length == 0))
        {
            return null;
        }

        CompactJws? keyBinding = null;
        if (parts[^1].Length > 0)
        {
            keyBinding = CompactJws.Parse(parts[^1]);
            if (keyBinding is null)
            {
                return null;
            }
        }

        var jwt = CompactJws.Parse(parts[0]);
        return jwt is null ? null : new SdJwt(jwt, parts[0], disclosures, keyBinding);
    }

    /// <summary>
    /// Splits an AP2 delegation chain (<c>~~</c>-joined, draft-gco-oauth-delegate-sd-jwt) into its tokens, restoring
    /// the trailing <c>~</c> that joining strips from every token but the last.
    /// </summary>
    public static IReadOnlyList<string> SplitChain(string value)
    {
        var segments = value.Split("~~");
        for (var i = 0; i < segments.Length - 1; i++)
        {
            var segment = segments[i];
            if (segment.EndsWith('~'))
            {
                continue;
            }

            var tail = segment.Contains('~', StringComparison.Ordinal) ? segment[(segment.LastIndexOf('~') + 1)..] : null;
            if (tail is null || tail.Split('.').Length != 3)
            {
                segments[i] = segment + "~";
            }
        }

        return segments;
    }

    public static string? Hash(string value, string? algorithm)
    {
        var bytes = Encoding.ASCII.GetBytes(value);
        byte[]? digest = algorithm switch
        {
            null or "sha-256" => SHA256.HashData(bytes),
            "sha-384" => SHA384.HashData(bytes),
            "sha-512" => SHA512.HashData(bytes),
            _ => null,
        };
        return digest is null ? null : Base64Url.EncodeToString(digest);
    }

    /// <summary>
    /// Replaces the digests in a verified payload with what the disclosures reveal (RFC 9901 §7.1). Array elements
    /// left undisclosed are dropped. Fails on a disclosure that is malformed, repeats a digest, shadows an existing
    /// claim, or that nothing references.
    /// </summary>
    public JsonObject? Resolve(JsonObject payload, out string? problem)
    {
        problem = null;
        var algorithm = DigestAlgorithm;
        if (algorithm is null || Hash(string.Empty, algorithm) is null)
        {
            problem = "The mandate names an unsupported `_sd_alg`.";
            return null;
        }

        Dictionary<string, JsonArray> byDigest = new(StringComparer.Ordinal);
        foreach (var disclosure in Disclosures)
        {
            if (CompactJws.Decode(disclosure) is not { } bytes || ParseArray(bytes) is not { Count: 2 or 3 } decoded
                || decoded[0] is not JsonValue salt || salt.GetValueKind() != JsonValueKind.String)
            {
                problem = "A mandate disclosure is not a valid SD-JWT disclosure.";
                return null;
            }

            if (!byDigest.TryAdd(Hash(disclosure, algorithm)!, decoded))
            {
                problem = "A mandate disclosure appears twice.";
                return null;
            }
        }

        HashSet<string> used = new(StringComparer.Ordinal);
        var resolved = (JsonObject)payload.DeepClone();
        resolved.Remove("_sd_alg");
        if (!ResolveNode(resolved, byDigest, used, out problem))
        {
            return null;
        }

        if (used.Count != byDigest.Count)
        {
            problem = "The mandate carries a disclosure that none of its claims reference.";
            return null;
        }

        return resolved;
    }

    private static bool ResolveNode(JsonNode? node, Dictionary<string, JsonArray> byDigest, HashSet<string> used, out string? problem)
    {
        problem = null;
        switch (node)
        {
            case JsonObject obj:
                if (obj["_sd"] is { } sd)
                {
                    if (sd is not JsonArray digests)
                    {
                        problem = "A mandate `_sd` claim is not an array.";
                        return false;
                    }

                    obj.Remove("_sd");
                    foreach (var digest in digests)
                    {
                        if (digest is not JsonValue value || value.GetValueKind() != JsonValueKind.String)
                        {
                            problem = "A mandate `_sd` digest is not a string.";
                            return false;
                        }

                        var key = value.GetValue<string>();
                        if (!byDigest.TryGetValue(key, out var disclosure))
                        {
                            continue;
                        }

                        if (!used.Add(key) || disclosure.Count != 3 || disclosure[1] is not JsonValue name
                            || name.GetValueKind() != JsonValueKind.String)
                        {
                            problem = "A mandate disclosure is used twice or does not name a claim.";
                            return false;
                        }

                        var claim = name.GetValue<string>();
                        if (claim is "_sd" or "..." || obj.ContainsKey(claim))
                        {
                            problem = $"The mandate discloses `{claim}`, which it may not.";
                            return false;
                        }

                        obj[claim] = disclosure[2]?.DeepClone();
                    }
                }

                foreach (var (_, child) in obj.ToList())
                {
                    if (!ResolveNode(child, byDigest, used, out problem))
                    {
                        return false;
                    }
                }

                return true;
            case JsonArray array:
                for (var i = array.Count - 1; i >= 0; i--)
                {
                    var element = array[i];
                    var reference = element switch
                    {
                        JsonObject { Count: 1 } r when r["..."] is JsonValue v && v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
                        _ => null,
                    };
                    if (reference is null)
                    {
                        continue;
                    }

                    if (!byDigest.TryGetValue(reference, out var disclosure))
                    {
                        array.RemoveAt(i);
                        continue;
                    }

                    if (!used.Add(reference) || disclosure.Count != 2)
                    {
                        problem = "A mandate array disclosure is used twice or is not an array element.";
                        return false;
                    }

                    array[i] = disclosure[1]?.DeepClone();
                }

                foreach (var child in array)
                {
                    if (!ResolveNode(child, byDigest, used, out problem))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return true;
        }
    }

    private static JsonArray? ParseArray(byte[] bytes)
    {
        try
        {
            return JsonNode.Parse(bytes, documentOptions: CompactJws.StrictJson) as JsonArray;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
