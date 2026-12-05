using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.UnitTests.Ucp.Signatures;

/// <summary>An agent profile as the fetcher would return it: cached until refreshed.</summary>
internal sealed class FakeProfiles : IPlatformProfileFetcher
{
    private JsonObject _cached = Profile();

    /// <summary>What the origin serves now; a refresh picks it up.</summary>
    public JsonObject Live { get; private set; } = Profile();

    public int Refreshes { get; private set; }

    public void Publish(params JsonObject[] keys)
    {
        Live = Profile(keys);
        _cached = Live;
    }

    /// <summary>The agent changed its profile, but the cache has not seen it yet.</summary>
    public void PublishLater(params JsonObject[] keys) => Live = Profile(keys);

    public Task<Result<JsonNode>> FetchAsync(Uri profileUrl, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success<JsonNode>(_cached.DeepClone()));

    public Task<Result<JsonNode>> RefreshAsync(Uri profileUrl, CancellationToken cancellationToken)
    {
        Refreshes++;
        _cached = Live;
        return FetchAsync(profileUrl, cancellationToken);
    }

    private static JsonObject Profile(params JsonObject[] keys) => new()
    {
        ["ucp"] = new JsonObject { ["version"] = "2026-08-25" },
        ["keys"] = new JsonArray([.. keys.Select(k => (JsonNode)k.DeepClone())]),
    };
}
