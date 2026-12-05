namespace UcpIntegrator.Domain.Shipping;

/// <summary>
/// One fallback shipping option (PLAN §3.6). A delivery rate applies where the buyer's city or region is one of
/// <see cref="Areas"/> (or anywhere when there are none) and is free from <see cref="FreeFromMinor"/> upwards.
/// </summary>
public sealed record ShippingRate(
    string Id,
    string Title,
    ShippingRateKind Kind,
    long PriceMinor,
    IReadOnlyList<string> Areas,
    long? FreeFromMinor = null,
    string? Estimate = null,
    string? PickupAddress = null)
{
    public const int MaxIdLength = 64;

    public const int MaxTextLength = 200;

    public const int MaxAreas = 100;

    public bool Serves(string? city, string? region) =>
        Kind == ShippingRateKind.Pickup
        || Areas.Count == 0
        || Areas.Any(a => string.Equals(a, city?.Trim(), StringComparison.OrdinalIgnoreCase)
                          || string.Equals(a, region?.Trim(), StringComparison.OrdinalIgnoreCase));

    public long PriceFor(long subtotalMinor) => FreeFromMinor is { } threshold && subtotalMinor >= threshold ? 0 : PriceMinor;
}
