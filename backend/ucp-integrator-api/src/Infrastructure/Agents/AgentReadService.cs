using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Infrastructure.Agents;

internal sealed class AgentReadService(NpgsqlDataSource dataSource) : IAgentReadService
{
    private const string Columns = """
        a.id, a.name, a.profile_url, a.status, a.registered_by_admin, a.rate_limit_per_minute,
        (select count(*) from agent_api_keys k where k.agent_id = a.id and k.revoked_at is null)::int as active_api_keys,
        a.created_at, a.status_changed_at, a.last_seen_at, a.last_auth_method, a.revision
        """;

    public async Task<IReadOnlyList<AgentSummaryDto>> ListAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<AgentRecord>(new CommandDefinition(
            $"""
            select {Columns} from agents a
            order by case a.status when 'PendingApproval' then 0 else 1 end, a.last_seen_at desc nulls last, a.created_at desc
            """,
            cancellationToken: cancellationToken));
        return [.. rows.Select(r => r.ToDto())];
    }

    public async Task<AgentDetailsDto?> GetAsync(AgentId id, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<AgentRecord>(new CommandDefinition(
            $"select {Columns} from agents a where a.id = @id", new { id = id.Value }, cancellationToken: cancellationToken));
        if (row is null)
        {
            return null;
        }

        var keys = await connection.QueryAsync<ApiKeyDto>(new CommandDefinition(
            """
            select id, prefix, label, created_at, revoked_at from agent_api_keys
            where agent_id = @id order by revoked_at is not null, created_at desc
            """,
            new { id = id.Value },
            cancellationToken: cancellationToken));
        return new AgentDetailsDto(row.ToDto(), [.. keys]);
    }

    private sealed class AgentRecord
    {
        public Guid Id { get; init; }

        public required string Name { get; init; }

        public required string ProfileUrl { get; init; }

        public required string Status { get; init; }

        public bool RegisteredByAdmin { get; init; }

        public int? RateLimitPerMinute { get; init; }

        public int ActiveApiKeys { get; init; }

        public DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset StatusChangedAt { get; init; }

        public DateTimeOffset? LastSeenAt { get; init; }

        public string? LastAuthMethod { get; init; }

        public int Revision { get; init; }

        public AgentSummaryDto ToDto() => new(
            Id, Name, ProfileUrl, Enum.Parse<AgentStatus>(Status), RegisteredByAdmin, RateLimitPerMinute, ActiveApiKeys, CreatedAt, StatusChangedAt,
            LastSeenAt, LastAuthMethod is null ? null : Enum.Parse<AgentAuthMethod>(LastAuthMethod), Revision);
    }
}
