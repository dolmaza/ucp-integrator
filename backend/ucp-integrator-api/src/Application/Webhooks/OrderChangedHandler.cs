using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Orders.Messages;
using UcpIntegrator.Application.Webhooks.Commands.DeliverWebhook;
using UcpIntegrator.Application.Webhooks.Commands.PrepareOrderWebhook;

namespace UcpIntegrator.Application.Webhooks;

/// <summary>Turns an order change into its webhook event and makes the first attempt at once; retries are the sweep's.</summary>
internal sealed class OrderChangedHandler(
    ICommandHandler<PrepareOrderWebhookCommand, Guid?> prepare, ICommandHandler<DeliverWebhookCommand> deliver)
    : IMessageHandler<OrderChangedMessage>
{
    public async Task HandleAsync(OrderChangedMessage message, CancellationToken cancellationToken)
    {
        var prepared = await prepare.HandleAsync(new PrepareOrderWebhookCommand(message.OrderId, message.Revision), cancellationToken);
        if (prepared.IsFailure)
        {
            throw new MessageRetryException(prepared.Error);
        }

        if (prepared.Value is { } deliveryId)
        {
            // The delivery is saved; if this attempt fails or dies, the sweep retries it.
            await deliver.HandleAsync(new DeliverWebhookCommand(deliveryId), cancellationToken);
        }
    }
}
