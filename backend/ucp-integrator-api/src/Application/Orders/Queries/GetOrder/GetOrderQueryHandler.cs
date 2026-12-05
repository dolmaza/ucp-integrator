using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Models.Order;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Orders;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Orders.Queries.GetOrder;

/// <summary>
/// Get Order (order/index.md): the full order as it stands. The platform is asked first, so the answer is current even
/// when its webhook has not arrived; if it cannot answer, the state last seen stands. Only the agent that placed the
/// order may read it.
/// </summary>
internal sealed class GetOrderQueryHandler(
    IOrderRepository orders, OrderSynchronizer synchronizer, IOrderSnapshotStore snapshots, OrderPermalinks permalinks, StoreSettingsProvider store)
    : IQueryHandler<GetOrderQuery, UcpOutcome<OrderResponse>>
{
    public async Task<Result<UcpOutcome<OrderResponse>>> HandleAsync(GetOrderQuery query, CancellationToken cancellationToken)
    {
        var ucp = query.Ucp;
        var order = await orders.FindByPlatformRefAsync(query.Id, cancellationToken);
        if (order is null || !order.BelongsTo(ucp.AgentProfileUrl))
        {
            var settings = await store.CurrentAsync(cancellationToken);
            return UcpOutcomes.Refuse<OrderResponse>(ucp.Refusal(
                C.Order, UcpMessage.Error(UcpErrorCodes.NotFound, "Order not found.", UcpSeverity.Unrecoverable), settings.Profile.StorefrontUrl));
        }

        var synced = await synchronizer.SyncAsync(ucp.Ports, order.PlatformOrderRef, cancellationToken);
        if (synced.IsSuccess && synced.Value is { } current)
        {
            order = current;
        }

        var snapshot = await snapshots.GetAsync(order.CheckoutSessionId, cancellationToken);
        var permalink = await permalinks.ForAsync(order, cancellationToken);
        return UcpOutcomes.Accept(OrderAssembler.Build(order, snapshot, ucp.Metadata(C.Order), permalink, ucp.Has(C.AddressDetails)));
    }
}
