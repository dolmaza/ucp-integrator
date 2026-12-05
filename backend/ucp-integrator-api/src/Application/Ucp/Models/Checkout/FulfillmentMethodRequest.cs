namespace UcpIntegrator.Application.Ucp.Models.Checkout;

public sealed record FulfillmentMethodRequest
{
    public string? Id { get; init; }

    public string? Type { get; init; }

    public IReadOnlyList<ShippingDestinationRequest>? Destinations { get; init; }

    public string? SelectedDestinationId { get; init; }

    public IReadOnlyList<FulfillmentGroupRequest>? Groups { get; init; }
}
