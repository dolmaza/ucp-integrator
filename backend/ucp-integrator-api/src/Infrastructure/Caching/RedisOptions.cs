namespace UcpIntegrator.Infrastructure.Caching;

public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    /// <summary>A StackExchange.Redis configuration string, e.g. <c>localhost:6379</c>.</summary>
    public string ConnectionString { get; init; } = "localhost:6379";

    /// <summary>Prefixes every key, so environments can share one Redis.</summary>
    public string KeyPrefix { get; init; } = "ucpi:";
}
