using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Ucp;

/// <summary>
/// Fetches agent profiles over the SSRF-guarded client: no redirects, a size cap, a short timeout. Profiles are
/// kept per their <c>Cache-Control</c> max-age, bounded by configuration and never less than the 60-second floor
/// (overview, Profile Caching; signatures.md, Key Discovery).
/// </summary>
internal sealed partial class PlatformProfileFetcher(
    IHttpClientFactory clients, IMemoryCache cache, IOptions<UcpOptions> options, TimeProvider clock, ILogger<PlatformProfileFetcher> logger)
    : IPlatformProfileFetcher
{
    /// <summary>When each origin was last fetched past the cache.</summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _refreshed = new(StringComparer.Ordinal);

    public Task<Result<JsonNode>> FetchAsync(Uri profileUrl, CancellationToken cancellationToken) =>
        FetchAsync(profileUrl, bypassCache: false, cancellationToken);

    public Task<Result<JsonNode>> RefreshAsync(Uri profileUrl, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var origin = profileUrl.GetLeftPart(UriPartial.Authority);
        var last = _refreshed.GetValueOrDefault(origin, DateTimeOffset.MinValue);
        var allowed = now - last >= options.Value.ProfileCacheMinTtl
                      && (last == DateTimeOffset.MinValue ? _refreshed.TryAdd(origin, now) : _refreshed.TryUpdate(origin, now, last));
        if (_refreshed.Count > 10_000)
        {
            _refreshed.Clear();
        }

        return FetchAsync(profileUrl, bypassCache: allowed, cancellationToken);
    }

    private async Task<Result<JsonNode>> FetchAsync(Uri profileUrl, bool bypassCache, CancellationToken cancellationToken)
    {
        var cacheKey = "ucp-profile:" + profileUrl.AbsoluteUri;
        if (!bypassCache && cache.TryGetValue<JsonNode>(cacheKey, out var cached) && cached is not null)
        {
            return cached.DeepClone();
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProfileFetchLimits.Timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, profileUrl);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await clients.CreateClient(ProfileFetchLimits.ClientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return UcpErrors.ProfileUnreachable($"The agent profile answered HTTP {(int)response.StatusCode}.");
            }

            if (response.Content.Headers.ContentLength > ProfileFetchLimits.MaxBytes)
            {
                return UcpErrors.ProfileMalformed("The agent profile is too large.");
            }

            var body = await ReadCappedAsync(response.Content, timeout.Token);
            if (body is null)
            {
                return UcpErrors.ProfileMalformed("The agent profile is too large.");
            }

            JsonNode? document;
            try
            {
                document = JsonNode.Parse(body);
            }
            catch (JsonException)
            {
                return UcpErrors.ProfileMalformed("The agent profile is not valid JSON.");
            }

            if (document is null)
            {
                return UcpErrors.ProfileMalformed("The agent profile is empty.");
            }

            if (Lifetime(response.Headers.CacheControl) is { } lifetime && lifetime > TimeSpan.Zero)
            {
                cache.Set(cacheKey, document.DeepClone(), new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = lifetime, Size = body.Length });
            }

            return document;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(logger, profileUrl.Host, exception.Message);
            return UcpErrors.ProfileUnreachable("The agent profile could not be fetched.");
        }
    }

    /// <summary>The origin's max-age within [floor, ceiling]; <c>no-store</c> and <c>no-cache</c> get the floor.</summary>
    private TimeSpan Lifetime(CacheControlHeaderValue? cacheControl)
    {
        var settings = options.Value;
        var lifetime = cacheControl is { NoStore: true } or { NoCache: true } ? settings.ProfileCacheMinTtl : cacheControl?.MaxAge ?? settings.ProfileCacheTtl;
        return TimeSpan.FromTicks(Math.Clamp(lifetime.Ticks, settings.ProfileCacheMinTtl.Ticks, Math.Max(settings.ProfileCacheMinTtl.Ticks, settings.ProfileCacheMaxTtl.Ticks)));
    }

    private static async Task<byte[]?> ReadCappedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > ProfileFetchLimits.MaxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Agent profile at {Host} unreachable: {Detail}")]
    private static partial void LogUnreachable(ILogger logger, string host, string detail);
}
