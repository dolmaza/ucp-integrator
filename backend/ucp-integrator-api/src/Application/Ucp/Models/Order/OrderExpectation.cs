using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Order;

/// <summary>shopping/types/expectation.json: how and where the buyer was told the items would arrive.</summary>
public sealed record OrderExpectation
{
    public required string Id { get; init; }

    public required IReadOnlyList<LineItemQuantity> LineItems { get; init; }

    public required string MethodType { get; init; }

    public required UcpPostalAddress Destination { get; init; }

    public string? Description { get; init; }

    public string? FulfillableOn { get; init; }
}
