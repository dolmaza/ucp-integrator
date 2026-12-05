using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Application.Orders;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Signatures;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Application.Webhooks.Commands.DeliverWebhook;

/// <summary>
/// Signs and sends the event, then records the outcome: delivered on a 2xx; otherwise the next attempt is scheduled
/// with backoff, until the retries run out and the event is dead-lettered (order.md: businesses MUST retry).
/// </summary>
internal sealed partial class DeliverWebhookCommandHandler(
    IWebhookDeliveryRepository deliveries,
    IWebhookPayloadStore payloads,
    IWebhookSender sender,
    WebhookSigner signer,
    IUnitOfWork unitOfWork,
    IOptions<UcpOptions> options,
    TimeProvider clock,
    ILogger<DeliverWebhookCommandHandler> logger)
    : ICommandHandler<DeliverWebhookCommand>
{
    public async Task<Result> HandleAsync(DeliverWebhookCommand command, CancellationToken cancellationToken)
    {
        var delivery = await deliveries.GetAsync(new WebhookDeliveryId(command.DeliveryId), cancellationToken);
        if (delivery is not { Status: WebhookDeliveryStatus.Pending })
        {
            return Result.Success();
        }

        var result = await AttemptAsync(delivery, cancellationToken);
        if (result.Succeeded)
        {
            delivery.Succeeded(result.StatusCode!.Value, clock.GetUtcNow());
        }
        else
        {
            delivery.Failed(result.StatusCode, result.Error ?? "The endpoint did not acknowledge the event.", WebhookRetryPolicy.Default, clock.GetUtcNow());
            if (delivery.Status == WebhookDeliveryStatus.DeadLettered)
            {
                LogDeadLettered(logger, delivery.Id.Value, delivery.PlatformOrderRef, delivery.Attempts);
            }
        }

        return await unitOfWork.SaveChangesAsync(WebhookErrors.ChangedConcurrently, cancellationToken);
    }

    private async Task<WebhookSendResult> AttemptAsync(WebhookDelivery delivery, CancellationToken cancellationToken)
    {
        if (await payloads.GetAsync(delivery.Id, cancellationToken) is not { } payload)
        {
            return new WebhookSendResult(null, "The event's body is gone (purged with the order's data).");
        }

        var url = new Uri(delivery.Url);
        var body = Encoding.UTF8.GetBytes(payload);
        var profile = $"{OrderPermalinks.GatewayOrigin(options.Value)}/.well-known/ucp";
        var headers = await signer.SignAsync(url, body, profile, delivery.Id.Value, delivery.OccurredAt, cancellationToken);
        return headers is null
            ? new WebhookSendResult(null, "The gateway has no active signing key; events are never sent unsigned.")
            : await sender.SendAsync(url, body, headers, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Webhook {DeliveryId} for order {OrderRef} dead-lettered after {Attempts} attempts")]
    private static partial void LogDeadLettered(ILogger logger, Guid deliveryId, string orderRef, int attempts);
}
