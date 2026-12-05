using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using UcpIntegrator.Application.Abstractions.Idempotency;
using UcpIntegrator.Infrastructure.Caching;

namespace UcpIntegrator.Infrastructure.Idempotency;

/// <summary>
/// One Redis key per <c>Idempotency-Key</c>: a pending marker claimed with <c>SET NX</c>, replaced by the stored
/// response once the request finishes. Any Redis failure answers <see cref="IdempotencyClaimOutcome.StoreUnavailable"/>.
/// </summary>
internal sealed partial class RedisIdempotencyStore(
    IConnectionMultiplexer redis, IOptions<RedisOptions> options, ILogger<RedisIdempotencyStore> logger) : IIdempotencyStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IdempotencyClaim> ClaimAsync(string key, string requestHash, TimeSpan claimTimeout, CancellationToken cancellationToken)
    {
        try
        {
            var db = redis.GetDatabase();
            var redisKey = Key(key);
            var pending = JsonSerializer.SerializeToUtf8Bytes(new Entry(requestHash, null), Json);
            if (await db.StringSetAsync(redisKey, pending, claimTimeout, When.NotExists).WaitAsync(cancellationToken))
            {
                return IdempotencyClaim.Claimed;
            }

            var stored = await db.StringGetAsync(redisKey).WaitAsync(cancellationToken);
            if (stored.IsNullOrEmpty)
            {
                // The previous claim expired between the two calls; claim again.
                return await db.StringSetAsync(redisKey, pending, claimTimeout, When.NotExists).WaitAsync(cancellationToken)
                    ? IdempotencyClaim.Claimed
                    : IdempotencyClaim.InFlight;
            }

            var entry = JsonSerializer.Deserialize<Entry>((byte[])stored!, Json)!;
            return entry.RequestHash != requestHash ? IdempotencyClaim.Mismatch
                : entry.Response is null ? IdempotencyClaim.InFlight
                : new IdempotencyClaim(IdempotencyClaimOutcome.Replay, entry.Response);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException or JsonException)
        {
            LogFailure(logger, "claim", exception);
            return IdempotencyClaim.Unavailable;
        }
    }

    public async Task CompleteAsync(string key, string requestHash, StoredResponse response, TimeSpan retention, CancellationToken cancellationToken)
    {
        try
        {
            await redis.GetDatabase()
                .StringSetAsync(Key(key), JsonSerializer.SerializeToUtf8Bytes(new Entry(requestHash, response), Json), retention)
                .WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            // The claim expires on its own; until then a retry is told the request is still in progress.
            LogFailure(logger, "complete", exception);
        }
    }

    public async Task ReleaseAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await redis.GetDatabase().KeyDeleteAsync(Key(key)).WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            LogFailure(logger, "release", exception);
        }
    }

    private RedisKey Key(string key) => options.Value.KeyPrefix + "idem:" + key;

    [LoggerMessage(Level = LogLevel.Error, Message = "Idempotency store {Operation} failed")]
    private static partial void LogFailure(ILogger logger, string operation, Exception exception);

    private sealed record Entry(string RequestHash, StoredResponse? Response);
}
