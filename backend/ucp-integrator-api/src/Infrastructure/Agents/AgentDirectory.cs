using System.Collections.Concurrent;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Infrastructure.Agents;

/// <summary>
/// Registry reads for the request path, cached for a few seconds: an admin's change applies at once on the instance
/// that made it (<see cref="Invalidate"/>) and within <see cref="Lifetime"/> on the others.
/// </summary>
internal sealed class AgentDirectory(NpgsqlDataSource dataSource, IMemoryCache cache) : IAgentDirectory
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SeenInterval = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<AgentId, DateTimeOffset> _seen = new();
    private long _generation;

    public Task<AgentAccess?> FindByProfileUrlAsync(string profileUrl, CancellationToken cancellationToken) =>
        CachedAsync(
            "url:" + profileUrl,
            "select id, profile_url, status, rate_limit_per_minute from agents where profile_url = @profileUrl",
            new { profileUrl },
            cancellationToken);

    public Task<AgentAccess?> FindByApiKeyAsync(string prefix, string hash, CancellationToken cancellationToken) =>
        CachedAsync(
            "key:" + hash,
            """
            select a.id, a.profile_url, a.status, a.rate_limit_per_minute
            from agent_api_keys k join agents a on a.id = k.agent_id
            where k.prefix = @prefix and k.hash = @hash and k.revoked_at is null
            """,
            new { prefix, hash },
            cancellationToken);

    public async Task RecordSeenAsync(AgentId agent, AgentAuthMethod method, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_seen.TryGetValue(agent, out var last) && now - last < SeenInterval)
        {
            return;
        }

        _seen[agent] = now;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            update agents set last_seen_at = @now, last_auth_method = @method
            where id = @id and (last_seen_at is null or last_seen_at < @threshold or last_auth_method is distinct from @method)
            """,
            new { id = agent.Value, now, threshold = now - SeenInterval, method = method.ToString() },
            cancellationToken: cancellationToken));
    }

    public void Invalidate() => Interlocked.Increment(ref _generation);

    private async Task<AgentAccess?> CachedAsync(string key, string sql, object parameters, CancellationToken cancellationToken)
    {
        var cacheKey = $"agent:{Interlocked.Read(ref _generation)}:{key}";
        if (cache.TryGetValue<AgentAccess>(cacheKey, out var cached))
        {
            return cached;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<AccessRecord>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
        if (row is null)
        {
            return null;
        }

        var access = new AgentAccess(new AgentId(row.Id), row.ProfileUrl, Enum.Parse<AgentStatus>(row.Status), row.RateLimitPerMinute);
        cache.Set(cacheKey, access, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = Lifetime, Size = 1 });
        return access;
    }

    private sealed class AccessRecord
    {
        public Guid Id { get; init; }

        public required string ProfileUrl { get; init; }

        public required string Status { get; init; }

        public int? RateLimitPerMinute { get; init; }
    }
}
