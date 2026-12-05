using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Orders.Commands.PollOrderChanges;

/// <summary>
/// Reads one page of changes and brings each order up to date. The cursor moves only past changes that were handled,
/// so an order the platform could not answer for is seen again on the next poll.
/// </summary>
/// <returns>How many changes the page held; a full page means more may be waiting.</returns>
internal sealed class PollOrderChangesCommandHandler(
    IActiveConnector connector, OrderSynchronizer synchronizer, IOrderPollCursorStore cursors, ILogger<PollOrderChangesCommandHandler> logger)
    : ICommandHandler<PollOrderChangesCommand, int>
{
    public async Task<Result<int>> HandleAsync(PollOrderChangesCommand command, CancellationToken cancellationToken)
    {
        if (await connector.GetAsync(cancellationToken) is not { OrderEvents: { } source } ports)
        {
            return 0;
        }

        var cursor = await cursors.GetAsync(ports.VersionNumber, cancellationToken);
        var page = await source.PollChangedSinceAsync(new PollOrderChangesInput(cursor), cancellationToken);
        if (page.IsFailure)
        {
            return PlatformFailures.Unavailable(logger, "orderEvents.pollChangedSince", page.Error);
        }

        foreach (var orderRef in page.Value.Changes.Select(c => c.OrderRef).Distinct(StringComparer.Ordinal))
        {
            var synced = await synchronizer.SyncAsync(ports, orderRef, cancellationToken);
            if (synced.IsFailure)
            {
                return synced.Error;
            }
        }

        if (page.Value.NextCursor is { } next && next != cursor)
        {
            await cursors.SetAsync(ports.VersionNumber, next, cancellationToken);
        }

        return page.Value.Changes.Count;
    }
}
