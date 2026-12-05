using UcpIntegrator.Domain.Shipping;

namespace UcpIntegrator.Application.Shipping.Dtos;

public sealed record ShippingRateDto(
    string Id,
    string Title,
    ShippingRateKind Kind,
    long PriceMinor,
    IReadOnlyList<string> Areas,
    long? FreeFromMinor,
    string? Estimate,
    string? PickupAddress)
{
    public static ShippingRateDto From(ShippingRate rate) =>
        new(rate.Id, rate.Title, rate.Kind, rate.PriceMinor, rate.Areas, rate.FreeFromMinor, rate.Estimate, rate.PickupAddress);

    public ShippingRate ToDomain() => new(Id, Title, Kind, PriceMinor, Areas ?? [], FreeFromMinor, Estimate, PickupAddress);
}
