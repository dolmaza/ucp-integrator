using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Orders.Commands.SyncPlatformOrder;
using UcpIntegrator.Application.Orders.Messages;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Orders;

internal sealed class PlatformOrderSignalHandler(ICommandHandler<SyncPlatformOrderCommand> sync) : IMessageHandler<PlatformOrderSignalMessage>
{
    public async Task HandleAsync(PlatformOrderSignalMessage message, CancellationToken cancellationToken)
    {
        var synced = await sync.HandleAsync(new SyncPlatformOrderCommand(message.PlatformOrderRef), cancellationToken);
        if (synced.IsFailure)
        {
            throw new MessageRetryException(synced.Error);
        }
    }
}
