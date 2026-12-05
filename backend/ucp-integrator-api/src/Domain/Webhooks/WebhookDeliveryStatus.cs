namespace UcpIntegrator.Domain.Webhooks;

public enum WebhookDeliveryStatus
{
    /// <summary>Waiting for its next attempt.</summary>
    Pending,
    Delivered,

    /// <summary>Every attempt failed; it waits in the dead-letter list until someone replays it.</summary>
    DeadLettered,
}
