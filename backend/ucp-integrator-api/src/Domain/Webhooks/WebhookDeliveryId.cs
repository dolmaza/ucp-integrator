namespace UcpIntegrator.Domain.Webhooks;

/// <summary>Also the delivery's <c>Webhook-Id</c>: every attempt at one event carries the same id (order.md, retries).</summary>
public readonly record struct WebhookDeliveryId(Guid Value)
{
    public static WebhookDeliveryId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
