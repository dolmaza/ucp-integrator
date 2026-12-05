using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Orders;

namespace UcpIntegrator.Application.Orders;

/// <summary>A completed checkout's order is followed from then on, saved with the completion itself.</summary>
internal sealed class PlaceOrderOnCheckoutCompleted(IOrderRepository orders) : IDomainEventSubscriber<CheckoutCompleted>
{
    public async Task HandleAsync(CheckoutCompleted domainEvent, CancellationToken cancellationToken)
    {
        if (await orders.FindByPlatformRefAsync(domainEvent.PlatformOrderRef, cancellationToken) is null)
        {
            orders.Add(Order.Place(domainEvent));
        }
    }
}
