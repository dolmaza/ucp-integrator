using UcpIntegrator.MockShop.Catalog;

namespace UcpIntegrator.MockShop.Carts;

/// <summary>Totals the way a typical Georgian shop computes them: VAT included in prices, shipping by city.</summary>
internal static class Pricing
{
    public static readonly IReadOnlyDictionary<string, decimal> CouponRates = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
    {
        ["WELCOME10"] = 0.10m,
        ["SUPRA20"] = 0.20m,
    };

    public static IReadOnlyList<ShippingMethod> MethodsFor(Cart cart) =>
    [
        string.Equals(cart.ShippingAddress?.City ?? "Tbilisi", "Tbilisi", StringComparison.OrdinalIgnoreCase)
            ? new("courier-tbilisi", "Courier, Tbilisi", "delivery", 5.00m, "same or next day")
            : new("courier-regions", "Courier, regions", "delivery", 10.00m, "2-3 days"),
        new("pickup-vake", "Pick up in Vake", "pickup", 0m, "from tomorrow"),
    ];

    public static CartTotals Totals(Cart cart, IReadOnlyDictionary<int, Product> products)
    {
        var subtotal = cart.Items.Sum(i => products[i.ProductId].Price * i.Quantity);
        List<AppliedCoupon> coupons = [.. cart.Coupons.Select(code => new AppliedCoupon(code, Math.Round(subtotal * CouponRates[code], 2)))];
        var shipping = MethodsFor(cart).SingleOrDefault(m => m.Id == cart.ShippingMethodId)?.Cost ?? 0m;
        var discount = coupons.Sum(c => c.Amount);
        return new(subtotal, coupons, discount, shipping, subtotal - discount + shipping);
    }
}
