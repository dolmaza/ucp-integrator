using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Domain.Orders;

namespace UcpIntegrator.Application.Orders;

internal static class OrderStates
{
    /// <returns>Null for a platform status that says nothing past the order's confirmation (pending, on hold).</returns>
    public static OrderState? From(OrderStatus status) => status switch
    {
        OrderStatus.Paid or OrderStatus.Processing => OrderState.Confirmed,
        OrderStatus.Shipped => OrderState.Shipped,
        OrderStatus.Completed => OrderState.Delivered,
        OrderStatus.Cancelled or OrderStatus.Failed => OrderState.Canceled,
        OrderStatus.Refunded => OrderState.Refunded,
        _ => null,
    };

    public static Shipment? From(CanonicalShipment? shipment) =>
        shipment is null ? null : new Shipment(Blank(shipment.Carrier), Blank(shipment.TrackingNumber), Blank(shipment.TrackingUrl));

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
