namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <summary>
/// A postal address; <see cref="District"/> and <see cref="Landmark"/> belong to the vendor extension
/// <c>com.ucpintegration.shopping.address_details</c> and are only sent when it was negotiated.
/// </summary>
public record UcpPostalAddress
{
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
