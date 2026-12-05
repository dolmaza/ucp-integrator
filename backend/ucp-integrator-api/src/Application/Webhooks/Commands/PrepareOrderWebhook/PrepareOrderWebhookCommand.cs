namespace UcpIntegrator.Application.Webhooks.Commands.PrepareOrderWebhook;

/// <summary>Makes the webhook event for one revision of an order: the full order as it is now, for its agent.</summary>
public sealed record PrepareOrderWebhookCommand(Guid OrderId, int Revision);
