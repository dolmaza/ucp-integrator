using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Mapping;

public static class TotalsMapping
{
    /// <summary>The cart's totals as the platform computed them; exactly one subtotal and one total.</summary>
    public static IReadOnlyList<UcpTotal> ForCart(CanonicalCart cart, bool withFulfillment)
    {
        List<UcpTotal> totals = [new("subtotal", cart.Subtotal.AmountMinor)];
        if (cart.DiscountTotal is { AmountMinor: > 0 } discount)
        {
            totals.Add(new UcpTotal("discount", -discount.AmountMinor));
        }

        if (withFulfillment && cart.SelectedFulfillmentOptionId is not null && cart.ShippingTotal is { } shipping)
        {
            totals.Add(new UcpTotal("fulfillment", shipping.AmountMinor));
        }

        if (cart.TaxTotal is { AmountMinor: > 0 } tax)
        {
            totals.Add(new UcpTotal("tax", tax.AmountMinor));
        }

        totals.Add(new UcpTotal("total", cart.Total.AmountMinor));
        return totals;
    }

    public static IReadOnlyList<UcpAppliedDiscount> Applied(CanonicalCart cart) =>
        [.. (cart.Discounts ?? []).Select(d => new UcpAppliedDiscount(d.Title ?? d.Code, d.Amount.AmountMinor, d.Code))];
}
