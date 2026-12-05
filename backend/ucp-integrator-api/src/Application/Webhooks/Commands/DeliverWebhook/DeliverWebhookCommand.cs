namespace UcpIntegrator.Application.Webhooks.Commands.DeliverWebhook;

/// <summary>Makes one attempt at a pending webhook event.</summary>
public sealed record DeliverWebhookCommand(Guid DeliveryId);
