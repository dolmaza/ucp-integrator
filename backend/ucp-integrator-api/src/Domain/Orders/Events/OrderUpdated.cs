using UcpIntegrator.BuildingBlocks.Domain;

namespace UcpIntegrator.Domain.Orders.Events;

/// <summary>The order's state or shipment changed on the platform.</summary>
public sealed record OrderUpdated(OrderId OrderId, int Revision, DateTimeOffset OccurredAt) : IDomainEvent;
