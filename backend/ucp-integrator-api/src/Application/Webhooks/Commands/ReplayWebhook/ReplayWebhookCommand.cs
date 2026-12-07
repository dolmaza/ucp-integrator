using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Webhooks.Commands.ReplayWebhook;

public sealed record ReplayWebhookCommand(Guid DeliveryId) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("webhook.replay", DeliveryId);
}
