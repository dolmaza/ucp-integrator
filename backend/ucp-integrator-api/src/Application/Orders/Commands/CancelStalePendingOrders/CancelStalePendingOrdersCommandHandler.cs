using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Orders.Commands.CancelStalePendingOrders;

/// <summary>
/// A pending order holds stock on the platform (ADR-0005), so one left unpaid is canceled after the timeout. The order
/// is read first: one the buyer paid at the last moment, or the platform put on hold for later payment, is confirmed
/// instead.
/// </summary>
/// <returns>How many sessions were settled.</returns>
internal sealed partial class CancelStalePendingOrdersCommandHandler(
    IActiveConnector connector,
    ICheckoutSessionRepository sessions,
    CheckoutWorkflow workflow,
    IOptions<OrderOptions> options,
    ILogger<CancelStalePendingOrdersCommandHandler> logger)
    : ICommandHandler<CancelStalePendingOrdersCommand, int>
{
    public async Task<Result<int>> HandleAsync(CancelStalePendingOrdersCommand command, CancellationToken cancellationToken)
    {
        if (await connector.GetAsync(cancellationToken) is not { } ports)
        {
            return 0;
        }

        var stale = await sessions.ListStalePendingAsync(workflow.Now - options.Value.PendingOrderTimeout, options.Value.PendingOrderBatchSize, cancellationToken);
        var settled = 0;
        foreach (var session in stale)
        {
            if (await SettleAsync(ports, session, cancellationToken))
            {
                settled++;
            }
        }

        return settled;
    }

    private async Task<bool> SettleAsync(CommercePorts ports, CheckoutSession session, CancellationToken cancellationToken)
    {
        var orderRef = new OrderRefInput(session.PlatformOrderRef!);
        var read = await ports.Order.GetAsync(orderRef, cancellationToken);
        if (read.IsFailure && !read.Error.Is(CanonicalErrorCode.NotFound))
        {
            LogUnsettled(logger, session.Id.Value, read.Error.Message);
            return false;
        }

        if (read.IsSuccess && read.Value.Status != OrderStatus.Pending)
        {
            // Settled on the platform after all: paid or on hold completes the session, canceled or failed ends it.
            // Either way the session leaves the sweep.
            var applied = workflow.ApplyPaymentStatus(session, read.Value);
            return applied.IsSuccess && (await workflow.SaveAsync(cancellationToken)).IsSuccess;
        }

        if (read.IsSuccess)
        {
            var canceled = await ports.Order.CancelAsync(orderRef, cancellationToken);
            if (canceled.IsFailure && !canceled.Error.Is(CanonicalErrorCode.NotFound))
            {
                LogUnsettled(logger, session.Id.Value, canceled.Error.Message);
                return false;
            }
        }

        var ended = session.Cancel(workflow.Now);
        if (ended.IsFailure)
        {
            return false;
        }

        LogCanceled(logger, session.Id.Value, session.PlatformOrderRef!);
        return (await workflow.SaveAsync(cancellationToken)).IsSuccess;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Checkout {SessionId}: pending order {OrderRef} canceled after waiting unpaid past the timeout")]
    private static partial void LogCanceled(ILogger logger, string sessionId, string orderRef);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checkout {SessionId}: its stale pending order could not be settled now; tried again next sweep: {Detail}")]
    private static partial void LogUnsettled(ILogger logger, string sessionId, string detail);
}
