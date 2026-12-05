using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Orders;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Orders;

namespace UcpIntegrator.Application.UnitTests.Orders;

public sealed class OrderAssemblerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private static Order Placed() => Order.Place(new CheckoutCompleted(
        CheckoutSessionId.New(), "1001", "https://agent.example/profile", "GEL", 3950, "GE-1001", null, Now));

    [Fact]
    public void Build_WithoutASnapshot_GivesTheOrderAndItsTotal()
    {
        var order = Placed();

        var response = OrderAssembler.Build(order, null, OrderAssembler.WebhookMetadata(), "https://gw.example/payments/return/x", withAddressDetails: false);

        response.Id.Should().Be("1001");
        response.CheckoutId.Should().Be(order.CheckoutSessionId.Value);
        response.PermalinkUrl.Should().Be("https://gw.example/payments/return/x");
        response.Currency.Should().Be("GEL");
        response.Totals.Should().ContainSingle().Which.Amount.Should().Be(3950);
        response.LineItems.Should().BeEmpty();
        response.Adjustments.Should().BeNull();
        response.Ucp.Capabilities.Should().ContainKey("dev.ucp.shopping.order");
    }

    [Fact]
    public void Build_ARefundedOrder_CarriesANegativeRefundAdjustment()
    {
        var order = Placed();
        order.Observe(OrderState.Refunded, null, Now.AddDays(1));

        var response = OrderAssembler.Build(order, null, OrderAssembler.WebhookMetadata(), "https://gw.example/x", withAddressDetails: false);

        var refund = response.Adjustments.Should().ContainSingle().Subject;
        refund.Type.Should().Be("refund");
        refund.Status.Should().Be("completed");
        refund.Totals.Should().ContainSingle().Which.Amount.Should().Be(-3950);
    }

    [Fact]
    public void Build_PrefersThePlatformsOwnOrderPage()
    {
        var order = Order.Place(new CheckoutCompleted(
            CheckoutSessionId.New(), "1001", "https://agent.example/profile", "GEL", 3950, null, "https://shop.test/orders/1001", Now));

        OrderAssembler.Build(order, null, OrderAssembler.WebhookMetadata(), "https://gw.example/x", false)
            .PermalinkUrl.Should().Be("https://shop.test/orders/1001");
    }

    [Theory]
    [InlineData(OrderStatus.Paid, OrderState.Confirmed)]
    [InlineData(OrderStatus.Processing, OrderState.Confirmed)]
    [InlineData(OrderStatus.Shipped, OrderState.Shipped)]
    [InlineData(OrderStatus.Completed, OrderState.Delivered)]
    [InlineData(OrderStatus.Cancelled, OrderState.Canceled)]
    [InlineData(OrderStatus.Failed, OrderState.Canceled)]
    [InlineData(OrderStatus.Refunded, OrderState.Refunded)]
    [InlineData(OrderStatus.Pending, null)]
    [InlineData(OrderStatus.OnHold, null)]
    public void States_MapThePlatformsStatus(OrderStatus status, OrderState? expected) =>
        OrderStates.From(status).Should().Be(expected);

    [Fact]
    public void States_ReadBlankTrackingFieldsAsAbsent() =>
        OrderStates.From(new CanonicalShipment(" ", " TRK1 ", "")).Should().Be(new Shipment(null, "TRK1", null));
}
