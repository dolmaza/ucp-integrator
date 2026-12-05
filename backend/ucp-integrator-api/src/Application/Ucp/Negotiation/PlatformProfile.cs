using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Ucp.Negotiation;

/// <summary>What negotiation needs from an agent platform's profile: its protocol version and capability versions.</summary>
public sealed partial record PlatformProfile(string Version, IReadOnlyDictionary<string, IReadOnlySet<string>> CapabilityVersions)
{
    /// <summary>
    /// Reads a fetched profile. Capability entries whose <c>schema</c> fails authority binding are dropped, as
    /// the business SHOULD do for defense in depth (overview, Business Requirements).
    /// </summary>
    public static Result<PlatformProfile> Parse(JsonNode? document)
    {
        if (document is not JsonObject root || root["ucp"] is not JsonObject ucp)
        {
            return UcpErrors.ProfileMalformed("The agent profile has no `ucp` object.");
        }

        if (Text(ucp["version"]) is not { } version || !VersionPattern().IsMatch(version))
        {
            return UcpErrors.ProfileMalformed("The agent profile's `ucp.version` is not a YYYY-MM-DD date.");
        }

        Dictionary<string, IReadOnlySet<string>> capabilities = new(StringComparer.Ordinal);
        if (ucp["capabilities"] is JsonObject declared)
        {
            foreach (var (name, entries) in declared)
            {
                if (!ReverseDomainPattern().IsMatch(name) || entries is not JsonArray array)
                {
                    continue;
                }

                HashSet<string> versions = [];
                foreach (var entry in array.OfType<JsonObject>())
                {
                    // capability.json#/$defs/platform_schema requires a schema; an entry without one has no contract
                    // bound to its namespace, so it does not count (AuthorityBinding refuses a missing URL).
                    if (Text(entry["version"]) is { } entryVersion && VersionPattern().IsMatch(entryVersion)
                        && AuthorityBinding.IsValid(name, Text(entry["schema"])))
                    {
                        versions.Add(entryVersion);
                    }
                }

                if (versions.Count > 0)
                {
                    capabilities[name] = versions;
                }
            }
        }
        else if (ucp["capabilities"] is not null)
        {
            return UcpErrors.ProfileMalformed("The agent profile's `ucp.capabilities` is not an object.");
        }

        return new PlatformProfile(version, capabilities);
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"^[a-z](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9_-]*[a-z0-9_])?)+$")]
    private static partial Regex ReverseDomainPattern();
}
