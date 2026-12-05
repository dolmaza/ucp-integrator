using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Infrastructure.Webhooks;

/// <summary>A row of <c>webhook_payloads</c>: one sealed body per delivery, deleted with it.</summary>
internal sealed class StoredWebhookPayload
{
    public required WebhookDeliveryId DeliveryId { get; init; }

    public required string Content { get; init; }
}
