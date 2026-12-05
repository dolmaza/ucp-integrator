using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Orders.Commands.SyncPlatformOrder;

internal sealed class SyncPlatformOrderCommandHandler(IActiveConnector connector, OrderSynchronizer synchronizer)
    : ICommandHandler<SyncPlatformOrderCommand>
{
    public async Task<Result> HandleAsync(SyncPlatformOrderCommand command, CancellationToken cancellationToken)
    {
        if (await connector.GetAsync(cancellationToken) is not { } ports)
        {
            return Result.Success();
        }

        var synced = await synchronizer.SyncAsync(ports, command.PlatformOrderRef, cancellationToken);
        return synced.IsFailure ? Result.Failure(synced.Error) : Result.Success();
    }
}
