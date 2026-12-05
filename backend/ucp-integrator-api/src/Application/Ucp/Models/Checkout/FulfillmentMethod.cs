namespace UcpIntegrator.Application.Ucp.Models.Checkout;

public sealed record FulfillmentMethod
{
    public required string Id { get; init; }

    public required string Type { get; init; }

    public required IReadOnlyList<string> LineItemIds { get; init; }

    public IReadOnlyList<FulfillmentDestination>? Destinations { get; init; }

    public string? SelectedDestinationId { get; init; }

    public IReadOnlyList<FulfillmentGroup>? Groups { get; init; }
}
