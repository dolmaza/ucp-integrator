using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Orders;

namespace UcpIntegrator.Application.Orders;

/// <summary>
/// Brings the gateway's view of one platform order up to date (ADR-0003: the platform is the source of truth). A
/// signal from the platform, a poll or an agent's read only says <em>which</em> order to look at; the order is read
/// back from the platform, the checkout waiting on its payment settled, and the followed order told what changed.
/// </summary>
internal sealed partial class OrderSynchronizer(
    IOrderRepository orders, ICheckoutSessionRepository sessions, CheckoutWorkflow workflow, ILogger<OrderSynchronizer> logger)
{
    public static readonly Error ChangedConcurrently =
        Error.Conflict("Order.ChangedConcurrently", "The order changed while it was being brought up to date.");

    /// <returns>The followed order after the update; null when the gateway follows no order by that reference.</returns>
    public async Task<Result<Order?>> SyncAsync(CommercePorts ports, string platformOrderRef, CancellationToken cancellationToken)
    {
        var followed = await orders.FindByPlatformRefAsync(platformOrderRef, cancellationToken);
        var session = followed is null ? await sessions.FindByPlatformOrderRefAsync(platformOrderRef, cancellationToken) : null;
        if (followed is null && session is not { IsAwaitingPayment: true })
        {
            return Result.Success<Order?>(null);
        }

        var read = await ports.Order.GetAsync(new OrderRefInput(platformOrderRef), cancellationToken);
        if (read.IsFailure)
        {
            if (read.Error.Is(CanonicalErrorCode.NotFound))
            {
                LogGone(logger, platformOrderRef);
                return followed;
            }

            return PlatformFailures.Unavailable(logger, "order.get", read.Error);
        }

        if (session is not null)
        {
            var settled = workflow.ApplyPaymentStatus(session, read.Value);
            if (settled.IsFailure)
            {
                return settled.Error;
            }
        }

        if (followed is not null && OrderStates.From(read.Value.Status) is { } state)
        {
            followed.Observe(state, OrderStates.From(read.Value.Shipment), workflow.Now);
        }

        var saved = await workflow.SaveAsync(cancellationToken);
        return saved.IsFailure ? ChangedConcurrently : followed;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The platform no longer has order {OrderRef}; its last known state stands")]
    private static partial void LogGone(ILogger logger, string orderRef);
}
