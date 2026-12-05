using UcpIntegrator.BuildingBlocks.Domain;

namespace UcpIntegrator.Domain.Orders.Events;

public sealed record OrderCreated(OrderId OrderId, int Revision, DateTimeOffset OccurredAt) : IDomainEvent;
