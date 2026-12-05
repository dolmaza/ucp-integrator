using Dapper;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.Webhooks;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Webhooks;

internal sealed class WebhookDeliveryRepository(UcpIntegratorDbContext db, NpgsqlDataSource dataSource) : IWebhookDeliveryRepository
{
    public Task<WebhookDelivery?> GetAsync(WebhookDeliveryId id, CancellationToken cancellationToken) =>
        db.WebhookDeliveries.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WebhookDeliveryId>> ClaimDueAsync(DateTimeOffset now, TimeSpan lease, int limit, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var ids = await connection.QueryAsync<Guid>(new CommandDefinition(
            """
            update webhook_deliveries set next_attempt_at = @leaseUntil, revision = revision + 1
            where id in (
                select id from webhook_deliveries
                where status = 'Pending' and next_attempt_at <= @now
                order by next_attempt_at
                limit @limit
                for update skip locked)
            returning id
            """,
            new { now, leaseUntil = now + lease, limit },
            cancellationToken: cancellationToken));
        return [.. ids.Select(id => new WebhookDeliveryId(id))];
    }

    public Task<bool> ExistsAsync(OrderId orderId, int orderRevision, CancellationToken cancellationToken) =>
        db.WebhookDeliveries.AnyAsync(d => d.OrderId == orderId && d.OrderRevision == orderRevision, cancellationToken);

    public void Add(WebhookDelivery delivery) => db.WebhookDeliveries.Add(delivery);
}
