using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.Orders.Events;

namespace UcpIntegrator.Domain.UnitTests.Orders;

public sealed class OrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    internal static CheckoutCompleted Completed(string orderRef = "1001") => new(
        CheckoutSessionId.New(), orderRef, "https://agent.example/profile", "GEL", 3950, "GE-1001", "https://shop.test/orders/1001", Now);

    [Fact]
    public void Place_TakesTheCompletedCheckout_AndAnnouncesRevisionOne()
    {
        var completed = Completed();

        var order = Order.Place(completed);

        order.PlatformOrderRef.Should().Be("1001");
        order.CheckoutSessionId.Should().Be(completed.SessionId);
        order.State.Should().Be(OrderState.Confirmed);
        order.Revision.Should().Be(1);
        order.DequeueDomainEvents().Should().ContainSingle().Which.Should().Be(new OrderCreated(order.Id, 1, Now));
    }

    [Fact]
    public void Observe_TheSameState_ChangesNothing()
    {
        var order = Order.Place(Completed());
        order.DequeueDomainEvents();

        order.Observe(OrderState.Confirmed, null, Now.AddMinutes(1)).Should().BeFalse();

        order.Revision.Should().Be(1);
        order.DequeueDomainEvents().Should().BeEmpty();
    }

    [Fact]
    public void Observe_Shipping_RecordsTheShipmentAndAnnouncesTheNextRevision()
    {
        var order = Order.Place(Completed());
        order.DequeueDomainEvents();
        var shipment = new Shipment("DHL", "TRK1", "https://tracking.example/TRK1");

        order.Observe(OrderState.Shipped, shipment, Now.AddHours(1)).Should().BeTrue();

        order.State.Should().Be(OrderState.Shipped);
        order.Shipment.Should().Be(shipment);
        order.ShippedAt.Should().Be(Now.AddHours(1));
        order.Revision.Should().Be(2);
        order.DequeueDomainEvents().Should().ContainSingle().Which.Should().Be(new OrderUpdated(order.Id, 2, Now.AddHours(1)));
    }

    [Fact]
    public void Observe_ANewTrackingNumber_IsAChangeEvenInTheSameState()
    {
        var order = Order.Place(Completed());
        order.Observe(OrderState.Shipped, new Shipment("DHL", "TRK1", null), Now);

        order.Observe(OrderState.Shipped, new Shipment("DHL", "TRK2", null), Now.AddHours(1)).Should().BeTrue();

        order.Shipment!.TrackingNumber.Should().Be("TRK2");
        order.Revision.Should().Be(3);
    }

    [Fact]
    public void Observe_AnEmptyShipment_KeepsTheOneKnown()
    {
        var order = Order.Place(Completed());
        order.Observe(OrderState.Shipped, new Shipment("DHL", "TRK1", null), Now);

        order.Observe(OrderState.Delivered, new Shipment(null, null, null), Now.AddDays(1)).Should().BeTrue();

        order.Shipment!.TrackingNumber.Should().Be("TRK1");
    }

    [Fact]
    public void Observe_Delivered_KeepsTheFirstShippedTime()
    {
        var order = Order.Place(Completed());
        order.Observe(OrderState.Shipped, null, Now);

        order.Observe(OrderState.Delivered, null, Now.AddDays(2));

        order.ShippedAt.Should().Be(Now);
        order.DeliveredAt.Should().Be(Now.AddDays(2));
    }

    [Fact]
    public void Observe_DeliveredWithoutShipping_MarksBoth()
    {
        var order = Order.Place(Completed());

        order.Observe(OrderState.Delivered, null, Now);

        order.ShippedAt.Should().Be(Now);
        order.DeliveredAt.Should().Be(Now);
    }

    [Fact]
    public void BelongsTo_OnlyTheAgentThatPlacedIt()
    {
        var order = Order.Place(Completed());

        order.BelongsTo("https://agent.example/profile").Should().BeTrue();
        order.BelongsTo("https://other.example/profile").Should().BeFalse();
    }
}
