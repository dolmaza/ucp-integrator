using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.Application.Monitoring;

namespace UcpIntegrator.Infrastructure.Monitoring;

internal sealed class AuditReadService(NpgsqlDataSource dataSource) : IAuditReadService
{
    private const string Columns = """
        e.id, e.occurred_at, e.request_id, e.transport, e.operation, e.capability, e.agent_profile_url, a.name as agent_name,
        e.buyer_linked, e.status_code, e.outcome, e.error_code, e.resource_id, e.resource_status, e.duration_ms
        """;

    public async Task<AuditPageDto> SearchAsync(AuditSearch search, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = (await connection.QueryAsync<SummaryRow>(new CommandDefinition(
            $"""
            select {Columns}
            from audit_entries e
            left join agents a on a.profile_url = e.agent_profile_url
            where (@from::timestamptz is null or e.occurred_at >= @from)
              and (@to::timestamptz is null or e.occurred_at < @to)
              and (@operation::text is null or e.operation = @operation)
              and (@outcome::text is null or e.outcome = @outcome)
              and (@transport::text is null or e.transport = @transport)
              and (@agent::text is null or e.agent_profile_url = @agent)
              and (@text::text is null or e.request_id = @text or e.resource_id = @text or e.error_code = @text)
              and (@beforeAt::timestamptz is null or (e.occurred_at, e.id) < (@beforeAt, @beforeId))
            order by e.occurred_at desc, e.id desc
            limit @take
            """,
            new
            {
                from = search.From,
                to = search.To,
                operation = search.Operation,
                outcome = search.Outcome,
                transport = search.Transport,
                agent = search.Agent,
                text = search.Text,
                beforeAt = search.Before?.At,
                beforeId = search.Before?.Id ?? Guid.Empty,
                take = search.Limit + 1,
            },
            cancellationToken: cancellationToken))).ToList();

        var more = rows.Count > search.Limit;
        var page = rows.Take(search.Limit).Select(r => r.ToDto()).ToList();
        var next = more ? AuditCursor.Encode(page[^1].OccurredAt, page[^1].Id) : null;
        return new AuditPageDto(page, next);
    }

    public async Task<AuditEntryDto?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<DetailRow>(new CommandDefinition(
            $"""
            select {Columns}, e.request_masked, e.response_masked, e.truncated,
                (e.request_sealed is not null or e.response_sealed is not null) as revealable
            from audit_entries e
            left join agents a on a.profile_url = e.agent_profile_url
            where e.id = @id
            """,
            new { id },
            cancellationToken: cancellationToken));
        if (row is null)
        {
            return null;
        }

        var reveals = await connection.QueryAsync<RevealRow>(new CommandDefinition(
            """
            select coalesce(u.email, '(deleted account)') as admin_email, r.revealed_at
            from audit_reveals r left join admin_users u on u.id = r.admin_id
            where r.entry_id = @id
            order by r.revealed_at desc
            """,
            new { id },
            cancellationToken: cancellationToken));
        return new AuditEntryDto(
            row.ToDto(), row.RequestMasked, row.ResponseMasked, row.Truncated, row.Revealable,
            [.. reveals.Select(r => new AuditRevealDto(r.AdminEmail, r.RevealedAt))]);
    }

    private class SummaryRow
    {
        public Guid Id { get; init; }

        public DateTimeOffset OccurredAt { get; init; }

        public string RequestId { get; init; } = string.Empty;

        public string Transport { get; init; } = string.Empty;

        public string Operation { get; init; } = string.Empty;

        public string Capability { get; init; } = string.Empty;

        public string? AgentProfileUrl { get; init; }

        public string? AgentName { get; init; }

        public bool BuyerLinked { get; init; }

        public int StatusCode { get; init; }

        public string Outcome { get; init; } = string.Empty;

        public string? ErrorCode { get; init; }

        public string? ResourceId { get; init; }

        public string? ResourceStatus { get; init; }

        public int DurationMs { get; init; }

        public AuditEntrySummaryDto ToDto() => new(
            Id, OccurredAt, RequestId, Transport, Operation, Capability, AgentProfileUrl, AgentName, BuyerLinked, StatusCode, Outcome,
            ErrorCode, ResourceId, ResourceStatus, DurationMs);
    }

    private sealed class DetailRow : SummaryRow
    {
        public string? RequestMasked { get; init; }

        public string? ResponseMasked { get; init; }

        public bool Truncated { get; init; }

        public bool Revealable { get; init; }
    }

    private sealed class RevealRow
    {
        public string AdminEmail { get; init; } = string.Empty;

        public DateTimeOffset RevealedAt { get; init; }
    }
}
