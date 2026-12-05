using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using UcpIntegrator.Application.Abstractions.Caching;

namespace UcpIntegrator.Infrastructure.Caching;

/// <summary>Cache-aside over Redis. Every failure reads as a miss or a skipped write: the cache is never the source.</summary>
internal sealed partial class RedisCacheStore(IConnectionMultiplexer redis, IOptions<RedisOptions> options, ILogger<RedisCacheStore> logger)
    : ICacheStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            var value = await redis.GetDatabase().StringGetAsync(options.Value.KeyPrefix + key).WaitAsync(cancellationToken);
            return value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<T>((byte[])value!, Json);
        }
        catch (Exception exception) when (exception is RedisException or JsonException or TimeoutException)
        {
            LogFailure(logger, "read", key, exception);
            return null;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan timeToLive, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            await redis.GetDatabase()
                .StringSetAsync(options.Value.KeyPrefix + key, JsonSerializer.SerializeToUtf8Bytes(value, Json), timeToLive)
                .WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            LogFailure(logger, "write", key, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cache {Operation} failed for {Key}; falling back to the source")]
    private static partial void LogFailure(ILogger logger, string operation, string key, Exception exception);
}
