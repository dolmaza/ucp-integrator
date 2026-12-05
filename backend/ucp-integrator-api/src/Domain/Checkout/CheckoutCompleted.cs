using UcpIntegrator.BuildingBlocks.Domain;

namespace UcpIntegrator.Domain.Checkout;

/// <summary>A checkout ended with an order that stands: paid, or accepted for later payment (cash on delivery).</summary>
public sealed record CheckoutCompleted(
    CheckoutSessionId SessionId,
    string PlatformOrderRef,
    string AgentProfileUrl,
    string Currency,
    long TotalMinor,
    string? OrderLabel,
    string? OrderUrl,
    DateTimeOffset OccurredAt) : IDomainEvent;
