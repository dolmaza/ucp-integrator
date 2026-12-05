namespace UcpIntegrator.Application.Ucp.Models.Order;

/// <summary>shopping/types/fulfillment_event.json: something that happened to the shipment, such as <c>shipped</c>.</summary>
public sealed record OrderFulfillmentEvent
{
    public required string Id { get; init; }

    public required string OccurredAt { get; init; }

    public required string Type { get; init; }

    public required IReadOnlyList<LineItemQuantity> LineItems { get; init; }

    public string? TrackingNumber { get; init; }

    public string? TrackingUrl { get; init; }

    public string? Carrier { get; init; }

    public string? Description { get; init; }
}
