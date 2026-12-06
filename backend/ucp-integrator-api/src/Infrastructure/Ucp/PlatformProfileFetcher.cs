using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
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
/// (overview, Profile Caching; signatures.md, Key Discovery). Failures are remembered briefly too: a bad answer per
/// URL, and an origin that repeatedly could not be reached as a whole; and only a few fetches run against one origin
/// at a time. The
/// <c>UCP-Agent</c> header is unauthenticated input, so each of these bounds what a caller can make the gateway send.
/// </summary>
internal sealed partial class PlatformProfileFetcher(
    IHttpClientFactory clients, IMemoryCache cache, IOptions<UcpOptions> options, TimeProvider clock, ILogger<PlatformProfileFetcher> logger)
    : IPlatformProfileFetcher
{
    /// <summary>When each origin was last fetched past the cache.</summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _refreshed = new(StringComparer.Ordinal);

    /// <summary>Fetches in flight per origin.</summary>
    private readonly ConcurrentDictionary<string, int> _inFlight = new(StringComparer.Ordinal);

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

        var origin = profileUrl.GetLeftPart(UriPartial.Authority);
        var failedKey = "ucp-profile-failed:" + profileUrl.AbsoluteUri;
        var downKey = "ucp-profile-down:" + origin;
        if (cache.TryGetValue<Error>(failedKey, out var failed) && failed is not null)
        {
            return failed;
        }

        if (cache.TryGetValue<Error>(downKey, out var down) && down is not null)
        {
            return down;
        }

        if (!TryEnter(origin))
        {
            return UcpErrors.ProfileUnreachable("Too many fetches of this origin's profiles are in progress; retry shortly.");
        }

        try
        {
            var (fetched, unreachable) = await FetchOnceAsync(profileUrl, cacheKey, cancellationToken);
            if (fetched.IsFailure && !cancellationToken.IsCancellationRequested)
            {
                if (!unreachable)
                {
                    Remember(failedKey, fetched.Error);
                }
                else if (CountUnreachable(origin) >= options.Value.ProfileOriginFailureThreshold)
                {
                    Remember(downKey, fetched.Error);
                }
            }

            return fetched;
        }
        finally
        {
            Leave(origin);
        }
    }

    /// <returns>The outcome, and whether the origin itself could not be reached (as against answering badly).</returns>
    private async Task<(Result<JsonNode> Fetched, bool Unreachable)> FetchOnceAsync(Uri profileUrl, string cacheKey, CancellationToken cancellationToken)
    {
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
                return (UcpErrors.ProfileUnreachable($"The agent profile answered HTTP {(int)response.StatusCode}."), false);
            }

            if (response.Content.Headers.ContentLength > ProfileFetchLimits.MaxBytes)
            {
                return (UcpErrors.ProfileMalformed("The agent profile is too large."), false);
            }

            var body = await ReadCappedAsync(response.Content, timeout.Token);
            if (body is null)
            {
                return (UcpErrors.ProfileMalformed("The agent profile is too large."), false);
            }

            JsonNode? document;
            try
            {
                document = JsonNode.Parse(body);
            }
            catch (JsonException)
            {
                return (UcpErrors.ProfileMalformed("The agent profile is not valid JSON."), false);
            }

            if (document is null)
            {
                return (UcpErrors.ProfileMalformed("The agent profile is empty."), false);
            }

            if (Lifetime(response.Headers.CacheControl) is { } lifetime && lifetime > TimeSpan.Zero)
            {
                cache.Set(cacheKey, document.DeepClone(), new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = lifetime, Size = body.Length });
            }

            return (document, false);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(logger, profileUrl.Host, exception.Message);
            return (UcpErrors.ProfileUnreachable("The agent profile could not be fetched."), true);
        }
    }

    /// <summary>How many times the origin could not be reached within the failure memory, this one included.</summary>
    private int CountUnreachable(string origin)
    {
        var ttl = options.Value.ProfileFailureCacheTtl;
        if (ttl <= TimeSpan.Zero)
        {
            return 0;
        }

        var counter = cache.GetOrCreate("ucp-profile-unreachable:" + origin, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = ttl;
            entry.Size = origin.Length + sizeof(int);
            return new StrongBox<int>();
        })!;
        return Interlocked.Increment(ref counter.Value);
    }

    private void Remember(string key, Error error)
    {
        if (options.Value.ProfileFailureCacheTtl is var ttl && ttl > TimeSpan.Zero)
        {
            cache.Set(key, error, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl, Size = key.Length + error.Message.Length });
        }
    }

    private bool TryEnter(string origin)
    {
        var max = Math.Max(1, options.Value.MaxConcurrentProfileFetchesPerOrigin);
        while (true)
        {
            var current = _inFlight.GetOrAdd(origin, 0);
            if (current >= max)
            {
                return false;
            }

            if (_inFlight.TryUpdate(origin, current + 1, current))
            {
                return true;
            }
        }
    }

    private void Leave(string origin)
    {
        while (_inFlight.TryGetValue(origin, out var current))
        {
            if (current <= 1 ? _inFlight.TryRemove(new KeyValuePair<string, int>(origin, current)) : _inFlight.TryUpdate(origin, current - 1, current))
            {
                return;
            }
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
