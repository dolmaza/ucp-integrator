using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Orders.Events;

namespace UcpIntegrator.Domain.Orders;

/// <summary>
/// An order an agent placed through a checkout, followed after the checkout ends so the agent hears of every change
/// (order capability, webhooks). Like the checkout it is thin (ADR-0003): the platform keeps the order itself; this
/// keeps who placed it, from which checkout, and the state last seen on the platform.
/// </summary>
public sealed class Order : AggregateRoot<OrderId>
{
    private Order(CheckoutCompleted completed)
        : base(OrderId.New())
    {
        PlatformOrderRef = completed.PlatformOrderRef;
        CheckoutSessionId = completed.SessionId;
        AgentProfileUrl = completed.AgentProfileUrl;
        Currency = completed.Currency;
        TotalMinor = completed.TotalMinor;
        Label = completed.OrderLabel;
        Url = completed.OrderUrl;
        State = OrderState.Confirmed;
        CreatedAt = completed.OccurredAt;
        UpdatedAt = completed.OccurredAt;
    }

    /// <summary>For EF Core materialization.</summary>
    private Order()
        : base(default)
    {
        PlatformOrderRef = string.Empty;
        AgentProfileUrl = string.Empty;
        Currency = string.Empty;
    }

    /// <summary>The platform's order reference; agents know the order by it (it is the checkout's <c>order.id</c>).</summary>
    public string PlatformOrderRef { get; }

    public CheckoutSessionId CheckoutSessionId { get; }

    /// <summary>The agent platform that placed the order; only it may read the order, and only it hears of changes.</summary>
    public string AgentProfileUrl { get; }

    public string Currency { get; }

    public long TotalMinor { get; }

    public string? Label { get; }

    public string? Url { get; }

    public OrderState State { get; private set; }

    public Shipment? Shipment { get; private set; }

    public DateTimeOffset? ShippedAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public DateTimeOffset? CanceledAt { get; private set; }

    public DateTimeOffset? RefundedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public int Revision { get; private set; } = 1;

    public static Order Place(CheckoutCompleted completed)
    {
        var order = new Order(completed);
        order.Raise(new OrderCreated(order.Id, order.Revision, completed.OccurredAt));
        return order;
    }

    public bool BelongsTo(string agentProfileUrl) => string.Equals(AgentProfileUrl, agentProfileUrl, StringComparison.Ordinal);

    /// <summary>
    /// Records the order as the platform reports it now. The platform is the source of truth, so any state is taken,
    /// even one that seems to step back; each milestone keeps the time it was first seen.
    /// </summary>
    /// <returns>Whether anything the agent sees changed.</returns>
    public bool Observe(OrderState state, Shipment? shipment, DateTimeOffset now)
    {
        var reported = shipment is { IsEmpty: false } ? shipment : null;
        var shipmentChanged = reported is not null && reported != Shipment;
        if (state == State && !shipmentChanged)
        {
            return false;
        }

        State = state;
        if (shipmentChanged)
        {
            Shipment = reported;
        }

        switch (state)
        {
            case OrderState.Shipped:
                ShippedAt ??= now;
                break;
            case OrderState.Delivered:
                ShippedAt ??= now;
                DeliveredAt ??= now;
                break;
            case OrderState.Canceled:
                CanceledAt ??= now;
                break;
            case OrderState.Refunded:
                RefundedAt ??= now;
                break;
        }

        UpdatedAt = now;
        Revision++;
        Raise(new OrderUpdated(Id, Revision, now));
        return true;
    }
}
