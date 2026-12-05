using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Application.Webhooks.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Application.Webhooks.Commands.ReplayWebhook;

/// <summary>Puts a dead-lettered event back in the queue; the Worker sends it on its next sweep.</summary>
internal sealed class ReplayWebhookCommandHandler(
    IWebhookDeliveryRepository deliveries, IWebhookDeliveryReadService reads, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<ReplayWebhookCommand, WebhookDeliveryDto>
{
    public async Task<Result<WebhookDeliveryDto>> HandleAsync(ReplayWebhookCommand command, CancellationToken cancellationToken)
    {
        var delivery = await deliveries.GetAsync(new WebhookDeliveryId(command.DeliveryId), cancellationToken);
        if (delivery is null)
        {
            return WebhookErrors.NotFound;
        }

        var replayed = delivery.Replay(clock.GetUtcNow());
        if (replayed.IsFailure)
        {
            return replayed.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(WebhookErrors.ChangedConcurrently, cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        return await reads.GetAsync(command.DeliveryId, cancellationToken) is { } dto ? dto : WebhookErrors.NotFound;
    }
}
