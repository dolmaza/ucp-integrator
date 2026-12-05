using UcpIntegrator.BuildingBlocks.Domain;

namespace UcpIntegrator.Application.Abstractions.Messaging;

/// <summary>
/// Reacts to a domain event inside the unit of work that raised it, before it commits: what the handler changes is
/// saved in the same transaction, or not at all.
/// </summary>
public interface IDomainEventSubscriber<in TEvent>
    where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}
