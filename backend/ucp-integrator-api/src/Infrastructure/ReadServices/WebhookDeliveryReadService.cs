using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Application.Webhooks;
using UcpIntegrator.Application.Webhooks.Dtos;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Infrastructure.ReadServices;

internal sealed class WebhookDeliveryReadService(NpgsqlDataSource dataSource) : IWebhookDeliveryReadService
{
    private const string Columns = """
        d.id, d.platform_order_ref as order_ref, d.order_revision, d.agent_profile_url, a.name as agent_name, d.url, d.status,
        d.attempts, d.occurred_at, d.next_attempt_at, d.last_attempt_at, d.last_status_code, d.last_error, d.delivered_at,
        d.created_at, d.revision
        from webhook_deliveries d
        left join agents a on a.profile_url = d.agent_profile_url
        """;

    public async Task<WebhookDeliveryPageDto> ListAsync(WebhookDeliveryStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        var filter = status?.ToString();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            $"""
            select {Columns}
            where @filter::text is null or d.status = @filter
            order by d.created_at desc, d.id
            limit @pageSize offset @offset
            """,
            new { filter, pageSize, offset = (page - 1) * pageSize },
            cancellationToken: cancellationToken));
        var counts = (await connection.QueryAsync<(string Status, int Count)>(new CommandDefinition(
                "select status, count(*)::int from webhook_deliveries group by status", cancellationToken: cancellationToken)))
            .ToDictionary(c => Wire(c.Status), c => c.Count);
        foreach (var name in Enum.GetValues<WebhookDeliveryStatus>().Select(WebhookDeliveryStatusNames.ToWire))
        {
            counts.TryAdd(name, 0);
        }

        var total = filter is null ? counts.Values.Sum() : counts[WebhookDeliveryStatusNames.ToWire(status!.Value)];
        return new WebhookDeliveryPageDto([.. rows.Select(r => r.ToDto())], total, page, pageSize, counts);
    }

    public async Task<WebhookDeliveryDto?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"select {Columns} where d.id = @id", new { id }, cancellationToken: cancellationToken));
        return row?.ToDto();
    }

    private static string Wire(string stored) => WebhookDeliveryStatusNames.ToWire(Enum.Parse<WebhookDeliveryStatus>(stored));

    private sealed class Row
    {
        public Guid Id { get; init; }

        public string OrderRef { get; init; } = string.Empty;

        public int OrderRevision { get; init; }

        public string AgentProfileUrl { get; init; } = string.Empty;

        public string? AgentName { get; init; }

        public string Url { get; init; } = string.Empty;

        public string Status { get; init; } = string.Empty;

        public int Attempts { get; init; }

        public DateTimeOffset OccurredAt { get; init; }

        public DateTimeOffset? NextAttemptAt { get; init; }

        public DateTimeOffset? LastAttemptAt { get; init; }

        public int? LastStatusCode { get; init; }

        public string? LastError { get; init; }

        public DateTimeOffset? DeliveredAt { get; init; }

        public DateTimeOffset CreatedAt { get; init; }

        public int Revision { get; init; }

        public WebhookDeliveryDto ToDto() => new(
            Id, OrderRef, OrderRevision, AgentProfileUrl, AgentName, Url, Wire(Status), Attempts, OccurredAt, NextAttemptAt, LastAttemptAt,
            LastStatusCode, LastError, DeliveredAt, CreatedAt, Revision);
    }
}
