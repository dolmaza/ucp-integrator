using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Webhooks;

public static class WebhookErrors
{
    public static readonly Error NotFound = Error.NotFound("Webhook.NotFound", "This webhook delivery does not exist.");

    public static readonly Error NotDeadLettered =
        Error.Conflict("Webhook.NotDeadLettered", "Only a delivery whose attempts all failed can be replayed.");

    public static readonly Error ChangedConcurrently =
        Error.Conflict("Webhook.ChangedConcurrently", "The delivery changed while this request ran. Reload and try again.");
}
