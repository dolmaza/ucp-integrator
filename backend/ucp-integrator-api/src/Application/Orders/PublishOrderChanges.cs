using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Orders.Messages;
using UcpIntegrator.Domain.Orders.Events;

namespace UcpIntegrator.Application.Orders;

/// <summary>Every change of an order goes out through the outbox, to become a webhook event for its agent.</summary>
internal sealed class PublishOrderChanges(IOutbox outbox) : IDomainEventSubscriber<OrderCreated>, IDomainEventSubscriber<OrderUpdated>
{
    public Task HandleAsync(OrderCreated domainEvent, CancellationToken cancellationToken)
    {
        outbox.Enqueue(new OrderChangedMessage(domainEvent.OrderId.Value, domainEvent.Revision));
        return Task.CompletedTask;
    }

    public Task HandleAsync(OrderUpdated domainEvent, CancellationToken cancellationToken)
    {
        outbox.Enqueue(new OrderChangedMessage(domainEvent.OrderId.Value, domainEvent.Revision));
        return Task.CompletedTask;
    }
}
