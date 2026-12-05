using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Order;

/// <summary>shopping/order.json: the full current-state snapshot, for Get Order and every webhook event alike.</summary>
public sealed record OrderResponse
{
    public required UcpResponseMetadata Ucp { get; init; }

    public required string Id { get; init; }

    public string? Label { get; init; }

    public required string CheckoutId { get; init; }

    public required string PermalinkUrl { get; init; }

    public required IReadOnlyList<OrderLineItem> LineItems { get; init; }

    public required OrderFulfillment Fulfillment { get; init; }

    public IReadOnlyList<OrderAdjustment>? Adjustments { get; init; }

    public required string Currency { get; init; }

    public required IReadOnlyList<UcpTotal> Totals { get; init; }

    public IReadOnlyList<UcpMessage>? Messages { get; init; }
}
