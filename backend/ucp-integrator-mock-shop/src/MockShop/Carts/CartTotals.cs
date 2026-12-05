namespace UcpIntegrator.MockShop.Carts;

internal sealed record CartTotals(decimal Subtotal, IReadOnlyList<AppliedCoupon> Coupons, decimal Discount, decimal Shipping, decimal Total);
