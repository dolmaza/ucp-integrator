using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using UcpIntegrator.Application.Abstractions.Idempotency;
using UcpIntegrator.Infrastructure.Caching;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.Idempotency;

/// <summary>
/// One Redis key per <c>Idempotency-Key</c>: a pending lease claimed with <c>SET NX</c> and tagged with its holder's
/// token, replaced by the stored response once the request finishes. Renewing, completing and releasing are
/// compare-and-set on the token (Lua), so only the holder changes the key. Any Redis failure answers
/// <see cref="IdempotencyClaimOutcome.StoreUnavailable"/>.
/// </summary>
internal sealed partial class RedisIdempotencyStore(
    IConnectionMultiplexer redis, PiiProtector pii, IOptions<RedisOptions> options, ILogger<RedisIdempotencyStore> logger) : IIdempotencyStore
{
    /// <summary>
    /// A stored response carries what the agent was answered, buyer details included. It is sealed (security review
    /// L5), so reading Redis does not give them up; the request hash and the lease stay in clear for the scripts.
    /// </summary>
    public const string ResponsePurpose = "idempotency/response";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Compare-and-set on the pending entry's owner; a stored response has none, so only a live lease matches.
    private static readonly LuaScript Renew = LuaScript.Prepare(
        "local v = redis.call('GET', @key) if v and cjson.decode(v)['owner'] == @token then return redis.call('PEXPIRE', @key, @ms) end return 0");
    private static readonly LuaScript Complete = LuaScript.Prepare(
        "local v = redis.call('GET', @key) if v and cjson.decode(v)['owner'] == @token then redis.call('SET', @key, @value, 'PX', @ms) return 1 end return 0");
    private static readonly LuaScript Release = LuaScript.Prepare(
        "local v = redis.call('GET', @key) if v and cjson.decode(v)['owner'] == @token then return redis.call('DEL', @key) end return 0");

    public async Task<IdempotencyClaim> ClaimAsync(string key, string requestHash, TimeSpan lease, CancellationToken cancellationToken)
    {
        try
        {
            var db = redis.GetDatabase();
            var redisKey = Key(key);
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            var pending = JsonSerializer.SerializeToUtf8Bytes(new Entry(requestHash, null, token, null), Json);
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (await db.StringSetAsync(redisKey, pending, lease, When.NotExists).WaitAsync(cancellationToken))
                {
                    return IdempotencyClaim.Claimed(token);
                }

                var stored = await db.StringGetAsync(redisKey).WaitAsync(cancellationToken);
                if (stored.IsNullOrEmpty)
                {
                    continue; // The previous lease expired between the two calls; claim again.
                }

                var entry = JsonSerializer.Deserialize<Entry>((byte[])stored!, Json)!;
                if (entry.RequestHash != requestHash)
                {
                    return IdempotencyClaim.Mismatch;
                }

                if (entry.Sealed is null)
                {
                    // Response: an entry stored in clear before responses were sealed; it expires with its retention.
                    return entry.Response is null ? IdempotencyClaim.InFlight : new IdempotencyClaim(IdempotencyClaimOutcome.Replay, entry.Response);
                }

                if (pii.Open(entry.Sealed, ResponsePurpose) is not { } json)
                {
                    // Sealed under a master key this process no longer holds. The request did run, so it is neither
                    // run again nor answered with a guess.
                    LogUnreadable(logger);
                    return IdempotencyClaim.Unavailable;
                }

                return new IdempotencyClaim(IdempotencyClaimOutcome.Replay, JsonSerializer.Deserialize<StoredResponse>(json, Json)!);
            }

            return IdempotencyClaim.InFlight;
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException or JsonException)
        {
            LogFailure(logger, "claim", exception);
            return IdempotencyClaim.Unavailable;
        }
    }

    public async Task<bool> RenewAsync(string key, string token, TimeSpan lease, CancellationToken cancellationToken)
    {
        try
        {
            var renewed = await redis.GetDatabase()
                .ScriptEvaluateAsync(Renew, new { key = Key(key), token, ms = (long)lease.TotalMilliseconds })
                .WaitAsync(cancellationToken);
            return (long)renewed == 1;
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            LogFailure(logger, "renew", exception);
            return false;
        }
    }

    public async Task CompleteAsync(
        string key, string token, string requestHash, StoredResponse response, TimeSpan retention, CancellationToken cancellationToken)
    {
        try
        {
            var sealedResponse = pii.Seal(JsonSerializer.Serialize(response, Json), ResponsePurpose);
            RedisValue value = JsonSerializer.SerializeToUtf8Bytes(new Entry(requestHash, null, null, sealedResponse), Json);
            var stored = await redis.GetDatabase()
                .ScriptEvaluateAsync(Complete, new { key = Key(key), token, value, ms = (long)retention.TotalMilliseconds })
                .WaitAsync(cancellationToken);
            if ((long)stored != 1)
            {
                LogLeaseLost(logger);
            }
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            // The lease expires on its own; until then a retry is told the request is still in progress.
            LogFailure(logger, "complete", exception);
        }
    }

    public async Task ReleaseAsync(string key, string token, CancellationToken cancellationToken)
    {
        try
        {
            await redis.GetDatabase().ScriptEvaluateAsync(Release, new { key = Key(key), token }).WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            LogFailure(logger, "release", exception);
        }
    }

    private RedisKey Key(string key) => options.Value.KeyPrefix + "idem:" + key;

    [LoggerMessage(Level = LogLevel.Error, Message = "Idempotency store {Operation} failed")]
    private static partial void LogFailure(ILogger logger, string operation, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A request finished after losing its idempotency lease; its response was not stored")]
    private static partial void LogLeaseLost(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "A stored idempotent response cannot be opened with the master keys held; the retry is refused until it expires")]
    private static partial void LogUnreadable(ILogger logger);

    private sealed record Entry(string RequestHash, StoredResponse? Response, string? Owner, string? Sealed);
}
