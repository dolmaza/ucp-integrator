using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Models.Order;
using UcpIntegrator.Domain.Orders;

namespace UcpIntegrator.Application.Orders;

/// <summary>
/// Renders an order as the full UCP order entity (shopping/order.json). The lines, totals and the fulfillment the buyer
/// chose come from the snapshot taken when the order was placed; what happened since comes from the order's state.
/// </summary>
internal static class OrderAssembler
{
    public static OrderResponse Build(Order order, OrderSnapshot? snapshot, UcpResponseMetadata metadata, string permalinkUrl, bool withAddressDetails)
    {
        var lines = snapshot?.Cart.Lines ?? [];
        var canceled = order.State == OrderState.Canceled;
        var sent = order.ShippedAt is not null && !canceled;
        List<LineItemQuantity> all = [.. lines.Select(l => new LineItemQuantity(LineItemMapping.IdOf(l), l.Quantity))];

        return new OrderResponse
        {
            Ucp = metadata,
            Id = order.PlatformOrderRef,
            Label = order.Label,
            CheckoutId = order.CheckoutSessionId.Value,
            PermalinkUrl = order.Url ?? permalinkUrl,
            LineItems = [.. lines.Select(line => Line(line, canceled, sent))],
            Fulfillment = new OrderFulfillment(Expectations(snapshot, all, withAddressDetails), Events(order, all)),
            Adjustments = Adjustments(order, all),
            Currency = order.Currency,
            Totals = snapshot is null ? [new UcpTotal("total", order.TotalMinor)] : TotalsMapping.ForCart(snapshot.Cart, withFulfillment: true),
        };
    }

    /// <summary>The <c>ucp</c> member of an order sent without a negotiated session: a webhook event.</summary>
    public static UcpResponseMetadata WebhookMetadata() => new()
    {
        Version = UcpProtocol.Version,
        Capabilities = new Dictionary<string, IReadOnlyList<CapabilityVersion>>
        {
            [UcpProtocol.Capabilities.Order] = [new CapabilityVersion(UcpProtocol.Version)],
        },
    };

    private static OrderLineItem Line(CartLine line, bool canceled, bool sent)
    {
        var checkoutLine = LineItemMapping.ToUcp(line);
        var total = canceled ? 0 : line.Quantity;
        var fulfilled = sent ? total : 0;
        var status = total == 0 ? "removed" : fulfilled == total ? "fulfilled" : fulfilled > 0 ? "partial" : "processing";
        return new OrderLineItem(checkoutLine.Id, checkoutLine.Item, new OrderLineQuantity(line.Quantity, total, fulfilled), checkoutLine.Totals, status);
    }

    private static List<OrderExpectation>? Expectations(OrderSnapshot? snapshot, List<LineItemQuantity> lines, bool withAddressDetails)
    {
        if (snapshot is not { Cart.ShippingAddress: { } address } || lines.Count == 0)
        {
            return null;
        }

        var option = snapshot.Options.FirstOrDefault(o => o.Id == snapshot.Cart.SelectedFulfillmentOptionId);
        if (option is { Kind: FulfillmentKind.Pickup })
        {
            return null;
        }

        return
        [
            new OrderExpectation
            {
                Id = "expectation_1",
                LineItems = lines,
                MethodType = "shipping",
                Destination = AddressMapping.ToPostalAddress(address, withAddressDetails),
                Description = option?.Title,
                FulfillableOn = "now",
            },
        ];
    }

    private static List<OrderFulfillmentEvent>? Events(Order order, List<LineItemQuantity> lines)
    {
        if (lines.Count == 0 || order.ShippedAt is not { } shippedAt)
        {
            return null;
        }

        List<OrderFulfillmentEvent> events = [Event("shipped", shippedAt, order, lines)];
        if (order.DeliveredAt is { } deliveredAt)
        {
            events.Add(Event("delivered", deliveredAt, order, lines));
        }

        return events;
    }

    private static OrderFulfillmentEvent Event(string type, DateTimeOffset at, Order order, List<LineItemQuantity> lines) => new()
    {
        Id = $"fulfillment_{type}",
        OccurredAt = UcpTime.Format(at),
        Type = type,
        LineItems = lines,
        Carrier = order.Shipment?.Carrier,
        TrackingNumber = order.Shipment?.TrackingNumber,
        TrackingUrl = order.Shipment?.TrackingUrl,
    };

    private static List<OrderAdjustment>? Adjustments(Order order, List<LineItemQuantity> lines)
    {
        List<OrderAdjustment> adjustments = [];
        if (order.CanceledAt is { } canceledAt)
        {
            adjustments.Add(new OrderAdjustment
            {
                Id = "adjustment_cancellation",
                Type = "cancellation",
                OccurredAt = UcpTime.Format(canceledAt),
                Status = "completed",
                LineItems = lines.Count == 0 ? null : [.. lines.Select(l => l with { Quantity = -l.Quantity })],
            });
        }

        if (order.RefundedAt is { } refundedAt)
        {
            adjustments.Add(new OrderAdjustment
            {
                Id = "adjustment_refund",
                Type = "refund",
                OccurredAt = UcpTime.Format(refundedAt),
                Status = "completed",
                Totals = [new UcpTotal("total", -order.TotalMinor)],
            });
        }

        return adjustments.Count > 0 ? adjustments : null;
    }
}
