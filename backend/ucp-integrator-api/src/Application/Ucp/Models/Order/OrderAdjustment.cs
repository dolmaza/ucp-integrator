using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Order;

/// <summary>shopping/types/adjustment.json: a post-order change such as a cancellation or a refund.</summary>
public sealed record OrderAdjustment
{
    public required string Id { get; init; }

    public required string Type { get; init; }

    public required string OccurredAt { get; init; }

    public required string Status { get; init; }

    public IReadOnlyList<LineItemQuantity>? LineItems { get; init; }

    public IReadOnlyList<UcpTotal>? Totals { get; init; }

    public string? Description { get; init; }
}
