using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Orders;

public static class PlatformWebhookErrors
{
    public static readonly Error Disabled =
        Error.NotFound("PlatformWebhook.Disabled", "Platform order webhooks are not set up on this gateway.");

    public static readonly Error Unauthorized =
        Error.Unauthorized("PlatformWebhook.Unauthorized", "The webhook signature is missing or wrong.");

    public static readonly Error Unreadable =
        Error.Validation("PlatformWebhook.Unreadable", "The webhook body names no order.");
}
