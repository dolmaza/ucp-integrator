using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Application.Abstractions.Webhooks;

/// <summary>
/// Keeps each webhook event's body exactly as first sent, so every retry carries the same bytes. Sealed at rest, as
/// the order it describes holds the buyer's address (ADR-0007).
/// </summary>
public interface IWebhookPayloadStore
{
    /// <summary>Adds the body to the unit of work, saved with the delivery.</summary>
    void Add(WebhookDeliveryId id, string body);

    Task<string?> GetAsync(WebhookDeliveryId id, CancellationToken cancellationToken);
}
