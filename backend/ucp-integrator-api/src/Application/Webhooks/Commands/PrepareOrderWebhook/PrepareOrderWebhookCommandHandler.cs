using System.Text.Json;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Application.Orders;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Application.Webhooks.Commands.PrepareOrderWebhook;

/// <summary>
/// Freezes the event's body when the change happens, so every attempt sends the same order (order.md: retries keep the
/// event's identity). An order whose agent declared no webhook gets no event; it can still read the order.
/// </summary>
/// <returns>The delivery to attempt now, or null when there is nothing to send.</returns>
internal sealed class PrepareOrderWebhookCommandHandler(
    IOrderRepository orders,
    IWebhookDeliveryRepository deliveries,
    IWebhookPayloadStore payloads,
    IOrderSnapshotStore snapshots,
    AgentWebhookTargets targets,
    OrderPermalinks permalinks,
    IUnitOfWork unitOfWork,
    IOptions<WebhookOptions> options,
    TimeProvider clock)
    : ICommandHandler<PrepareOrderWebhookCommand, Guid?>
{
    public async Task<Result<Guid?>> HandleAsync(PrepareOrderWebhookCommand command, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(new OrderId(command.OrderId), cancellationToken);
        if (order is null || await deliveries.ExistsAsync(order.Id, command.Revision, cancellationToken))
        {
            return Result.Success<Guid?>(null);
        }

        var target = await targets.FindAsync(order.AgentProfileUrl, cancellationToken);
        if (target.IsFailure)
        {
            return target.Error;
        }

        if (target.Value is null)
        {
            return Result.Success<Guid?>(null);
        }

        var snapshot = await snapshots.GetAsync(order.CheckoutSessionId, cancellationToken);
        var permalink = await permalinks.ForAsync(order, cancellationToken);
        var body = OrderAssembler.Build(order, snapshot, OrderAssembler.WebhookMetadata(), permalink, target.Value.AddressDetails);

        // Several changes can land before this runs; the event reports the order as it is now, under the newest revision.
        if (order.Revision != command.Revision && await deliveries.ExistsAsync(order.Id, order.Revision, cancellationToken))
        {
            return Result.Success<Guid?>(null);
        }

        var delivery = WebhookDelivery.Schedule(order, target.Value.Url.AbsoluteUri, clock.GetUtcNow(), options.Value.AttemptLease);
        deliveries.Add(delivery);
        payloads.Add(delivery.Id, JsonSerializer.Serialize(body, UcpJson.Options));
        var saved = await unitOfWork.SaveChangesAsync(WebhookErrors.ChangedConcurrently, cancellationToken);
        return saved.IsFailure ? Result.Success<Guid?>(null) : delivery.Id.Value;
    }
}
