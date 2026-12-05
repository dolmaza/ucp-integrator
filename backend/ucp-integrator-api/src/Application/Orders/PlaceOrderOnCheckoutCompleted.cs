using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Orders;

namespace UcpIntegrator.Application.Orders;

/// <summary>
/// A completed checkout's order is followed from then on, saved with the completion itself. The platform is the source
/// of truth for its references (ADR-0003): one that now names another checkout's order means the platform handed it
/// out again (a store rebuilt, or the connector moved to another store), so the order followed under it is stale and
/// is replaced, its webhook history with it.
/// </summary>
internal sealed class PlaceOrderOnCheckoutCompleted(IOrderRepository orders) : IDomainEventSubscriber<CheckoutCompleted>
{
    public async Task HandleAsync(CheckoutCompleted domainEvent, CancellationToken cancellationToken)
    {
        var followed = await orders.FindByPlatformRefAsync(domainEvent.PlatformOrderRef, cancellationToken);
        if (followed?.CheckoutSessionId == domainEvent.SessionId)
        {
            return;
        }

        if (followed is not null)
        {
            orders.Remove(followed);
        }

        orders.Add(Order.Place(domainEvent));
    }
}
