using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Webhooks;

/// <summary>What an agent platform's profile says about receiving order events, read when an event happens.</summary>
/// <param name="Url">The order capability's <c>config.webhook_url</c>.</param>
/// <param name="AddressDetails">Whether it takes the address details extension, so addresses keep district and landmark.</param>
public sealed record AgentWebhookTarget(Uri Url, bool AddressDetails);

/// <summary>
/// Finds where an agent platform takes order events: the <c>webhook_url</c> it declared for
/// <c>dev.ucp.shopping.order</c> in its profile (order.json, platform_schema). The profile is read when the event
/// happens, cached as negotiation caches it, so a platform that moves its endpoint is followed.
/// </summary>
internal sealed partial class AgentWebhookTargets(IPlatformProfileFetcher profiles, ILogger<AgentWebhookTargets> logger)
{
    /// <returns>Null when the agent takes no order events; a failure when its profile cannot be read now.</returns>
    public async Task<Result<AgentWebhookTarget?>> FindAsync(string agentProfileUrl, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(agentProfileUrl, UriKind.Absolute, out var profileUrl))
        {
            return Result.Success<AgentWebhookTarget?>(null);
        }

        var fetched = await profiles.FetchAsync(profileUrl, cancellationToken);
        if (fetched.IsFailure)
        {
            LogProfileUnavailable(logger, profileUrl.Host, fetched.Error.Message);
            return fetched.Error;
        }

        if (WebhookUrl(fetched.Value) is not { } url)
        {
            return Result.Success<AgentWebhookTarget?>(null);
        }

        var parsed = PlatformProfile.Parse(fetched.Value);
        return new AgentWebhookTarget(url, parsed.IsSuccess && parsed.Value.CapabilityVersions.ContainsKey(UcpProtocol.Capabilities.AddressDetails));
    }

    internal static Uri? WebhookUrl(JsonNode profile)
    {
        if (profile["ucp"]?["capabilities"]?[UcpProtocol.Capabilities.Order] is not JsonArray entries)
        {
            return null;
        }

        foreach (var entry in entries.OfType<JsonObject>())
        {
            if (entry["config"]?["webhook_url"] is JsonValue value && value.TryGetValue<string>(out var text)
                && Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme is "https" or "http")
            {
                return url;
            }
        }

        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Agent profile at {Host} unavailable for an order event; the event waits and is tried again: {Detail}")]
    private static partial void LogProfileUnavailable(ILogger logger, string host, string detail);
}
