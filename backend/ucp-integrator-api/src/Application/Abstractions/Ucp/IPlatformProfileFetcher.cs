using UcpIntegrator.BuildingBlocks.Results;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Abstractions.Ucp;

/// <summary>Fetches an agent platform's UCP profile, SSRF-guarded and cached per its HTTP caching headers.</summary>
public interface IPlatformProfileFetcher
{
    /// <returns>The parsed JSON document, or <c>profile_unreachable</c> / <c>profile_malformed</c>.</returns>
    Task<Result<JsonNode>> FetchAsync(Uri profileUrl, CancellationToken cancellationToken);

    /// <summary>
    /// Fetches the profile again past the cache, as a verifier does once when a signature names an unknown <c>kid</c>.
    /// At most once per origin per <see cref="Application.Ucp.UcpOptions.ProfileCacheMinTtl"/>; within it the cached
    /// document comes back.
    /// </summary>
    Task<Result<JsonNode>> RefreshAsync(Uri profileUrl, CancellationToken cancellationToken);
}
