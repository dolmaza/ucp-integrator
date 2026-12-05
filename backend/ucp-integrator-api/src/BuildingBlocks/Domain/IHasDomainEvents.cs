namespace UcpIntegrator.BuildingBlocks.Domain;

/// <summary>An aggregate whose events the unit of work collects before it commits.</summary>
public interface IHasDomainEvents
{
    IReadOnlyCollection<IDomainEvent> DequeueDomainEvents();
}
