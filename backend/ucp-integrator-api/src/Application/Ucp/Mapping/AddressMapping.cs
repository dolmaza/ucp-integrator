using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Mapping;

public static class AddressMapping
{
    /// <returns>The address, or <c>null</c> with the JSONPath-relative names of the missing fields.</returns>
    public static (CanonicalAddress? Address, IReadOnlyList<string> Missing) ToCanonical(UcpPostalAddress address, bool withDetails)
    {
        List<string> missing = [];
        if (string.IsNullOrWhiteSpace(address.StreetAddress))
        {
            missing.Add("street_address");
        }

        if (string.IsNullOrWhiteSpace(address.AddressLocality))
        {
            missing.Add("address_locality");
        }

        if (string.IsNullOrWhiteSpace(address.AddressCountry))
        {
            missing.Add("address_country");
        }

        if (missing.Count > 0)
        {
            return (null, missing);
        }

        return (new CanonicalAddress(
            Line1: address.StreetAddress!.Trim(),
            City: address.AddressLocality!.Trim(),
            CountryCode: address.AddressCountry!.Trim().ToUpperInvariant(),
            FullName: BuyerMapping.JoinName(address.FirstName, address.LastName),
            Phone: Blank(address.PhoneNumber),
            Line2: Blank(address.ExtendedAddress),
            Region: Blank(address.AddressRegion),
            District: withDetails ? Blank(address.District) : null,
            PostalCode: Blank(address.PostalCode),
            Landmark: withDetails ? Blank(address.Landmark) : null), []);
    }

    public static UcpPostalAddress ToPostalAddress(CanonicalAddress address, bool withDetails)
    {
        var (first, last) = BuyerMapping.SplitName(address.FullName);
        return new UcpPostalAddress
        {
            StreetAddress = address.Line1,
            ExtendedAddress = address.Line2,
            AddressLocality = address.City,
            AddressRegion = address.Region,
            AddressCountry = address.CountryCode,
            PostalCode = address.PostalCode,
            FirstName = first,
            LastName = last,
            PhoneNumber = address.Phone,
            District = withDetails ? address.District : null,
            Landmark = withDetails ? address.Landmark : null,
        };
    }

    public static FulfillmentDestination ToShippingDestination(string id, CanonicalAddress address, bool withDetails)
    {
        var (first, last) = BuyerMapping.SplitName(address.FullName);
        return new FulfillmentDestination
        {
            Id = id,
            Type = "shipping_address",
            StreetAddress = address.Line1,
            ExtendedAddress = address.Line2,
            AddressLocality = address.City,
            AddressRegion = address.Region,
            AddressCountry = address.CountryCode,
            PostalCode = address.PostalCode,
            FirstName = first,
            LastName = last,
            PhoneNumber = address.Phone,
            District = withDetails ? address.District : null,
            Landmark = withDetails ? address.Landmark : null,
        };
    }

    /// <summary>Whether two addresses would deliver to the same place, so an unchanged one isn't re-sent.</summary>
    public static bool Same(CanonicalAddress? current, CanonicalAddress requested) =>
        current is not null
        && string.Equals(current.Line1, requested.Line1, StringComparison.Ordinal)
        && string.Equals(current.Line2, requested.Line2, StringComparison.Ordinal)
        && string.Equals(current.City, requested.City, StringComparison.Ordinal)
        && string.Equals(current.Region, requested.Region, StringComparison.Ordinal)
        && string.Equals(current.CountryCode, requested.CountryCode, StringComparison.OrdinalIgnoreCase)
        && string.Equals(current.PostalCode, requested.PostalCode, StringComparison.Ordinal)
        && string.Equals(current.FullName, requested.FullName, StringComparison.Ordinal)
        && string.Equals(current.Phone, requested.Phone, StringComparison.Ordinal)
        && string.Equals(current.District, requested.District, StringComparison.Ordinal)
        && string.Equals(current.Landmark, requested.Landmark, StringComparison.Ordinal);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
