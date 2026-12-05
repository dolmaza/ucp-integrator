using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace UcpIntegrator.Infrastructure.Caching;

/// <summary>
/// Degraded rather than unhealthy when Redis is down: catalog reads still work uncached, only idempotent writes stop.
/// </summary>
internal sealed class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var latency = await redis.GetDatabase().PingAsync().WaitAsync(cancellationToken);
            return HealthCheckResult.Healthy($"PING {latency.TotalMilliseconds:0} ms");
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            return HealthCheckResult.Degraded("Redis is unreachable.", exception);
        }
    }
}
