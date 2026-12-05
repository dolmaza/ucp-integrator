namespace UcpIntegrator.Domain.Webhooks;

public interface IWebhookDeliveryRepository
{
    Task<WebhookDelivery?> GetAsync(WebhookDeliveryId id, CancellationToken cancellationToken);

    /// <summary>
    /// Takes up to <paramref name="limit"/> deliveries whose next attempt is due, pushing that attempt
    /// <paramref name="lease"/> into the future so no other worker takes them meanwhile.
    /// </summary>
    Task<IReadOnlyList<WebhookDeliveryId>> ClaimDueAsync(DateTimeOffset now, TimeSpan lease, int limit, CancellationToken cancellationToken);

    /// <summary>Whether the event for this revision of the order was already made, as a message seen twice would.</summary>
    Task<bool> ExistsAsync(Orders.OrderId orderId, int orderRevision, CancellationToken cancellationToken);

    void Add(WebhookDelivery delivery);
}
