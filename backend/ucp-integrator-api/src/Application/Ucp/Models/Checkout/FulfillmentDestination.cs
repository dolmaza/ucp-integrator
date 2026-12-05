using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Checkout;

/// <summary>
/// A shipping address (<c>type: shipping_address</c>, postal fields inline) or a pickup location
/// (<c>type: business_location</c>, with a name and an address).
/// </summary>
public sealed record FulfillmentDestination
{
    public required string Id { get; init; }

    public required string Type { get; init; }

    public string? Name { get; init; }

    public UcpPostalAddress? Address { get; init; }

    public string? StreetAddress { get; init; }

    public string? ExtendedAddress { get; init; }

    public string? AddressLocality { get; init; }

    public string? AddressRegion { get; init; }

    public string? AddressCountry { get; init; }

    public string? PostalCode { get; init; }

    public string? FirstName { get; init; }

    public string? LastName { get; init; }

    public string? PhoneNumber { get; init; }

    public string? District { get; init; }

    public string? Landmark { get; init; }
}
