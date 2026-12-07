using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Application.Monitoring;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Infrastructure.Agents;

/// <summary>
/// A token bucket per agent in Redis, so every instance spends from the same budget: capacity is the per-minute
/// limit, refilled continuously at limit/60 a second. The script runs atomically, with Redis's clock.
/// </summary>
internal sealed partial class RedisAgentRateLimiter(IConnectionMultiplexer redis, ILogger<RedisAgentRateLimiter> logger) : IAgentRateLimiter
{
    // KEYS[1] bucket; ARGV[1] capacity; returns {admitted, milliseconds until the next token}.
    private const string Script = """
        local capacity = tonumber(ARGV[1])
        local rate = capacity / 60000
        local t = redis.call('TIME')
        local now = tonumber(t[1]) * 1000 + math.floor(tonumber(t[2]) / 1000)
        local state = redis.call('HMGET', KEYS[1], 'tokens', 'at')
        local tokens = tonumber(state[1]) or capacity
        local at = tonumber(state[2]) or now
        tokens = math.min(capacity, tokens + math.max(0, now - at) * rate)
        local admitted = 0
        if tokens >= 1 then
          tokens = tokens - 1
          admitted = 1
        end
        redis.call('HSET', KEYS[1], 'tokens', tostring(tokens), 'at', tostring(now))
        redis.call('PEXPIRE', KEYS[1], 120000)
        if admitted == 1 then return {1, 0} end
        return {0, math.ceil((1 - tokens) / rate)}
        """;

    public async Task<RateLimitDecision> AcquireAsync(AgentId agent, int perMinute, CancellationToken cancellationToken)
    {
        try
        {
            var result = (RedisResult[]?)await redis.GetDatabase().ScriptEvaluateAsync(Script, [$"ucp:rate:{agent.Value:N}"], [perMinute]);
            if (result is not { Length: 2 } || (long)result[0] == 1)
            {
                return RateLimitDecision.Admit;
            }

            return new RateLimitDecision(false, TimeSpan.FromMilliseconds(Math.Max(1000, (long)result[1])));
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            LogUnavailable(logger, exception.Message);
            GatewayMetrics.RecordRateLimitBypassed();
            return RateLimitDecision.Admit;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Agent rate limiting is off while Redis is unreachable: {Detail}")]
    private static partial void LogUnavailable(ILogger logger, string detail);
}
