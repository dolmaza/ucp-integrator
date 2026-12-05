using UcpIntegrator.MockShop.Carts;
using UcpIntegrator.MockShop.Catalog;
using UcpIntegrator.MockShop.Customers;
using UcpIntegrator.MockShop.Orders;
using UcpIntegrator.MockShop.Store;

namespace UcpIntegrator.MockShop;

/// <summary>
/// The shop's own JSON dialect (snake_case on the wire, decimal prices, integer ids, its own status words):
/// deliberately unlike the canonical shape, so a connector has real mapping to do.
/// </summary>
internal static class Views
{
    public static object ProductView(Product p, string? language, string publicBaseUrl) => new
    {
        p.Id,
        p.Sku,
        Name = p.NameIn(language),
        p.Description,
        p.Price,
        p.RegularPrice,
        Currency = "GEL",
        p.Stock,
        InStock = p.Stock > 0,
        p.Category,
        Images = new[] { $"{publicBaseUrl}/images/{p.Sku.ToLowerInvariant()}.jpg" },
        Permalink = $"{publicBaseUrl}/product/{p.Id}",
    };

    public static object PageView(int page, int perPage, int total) => new
    {
        Page = page,
        PerPage = perPage,
        Total = total,
        TotalPages = (int)Math.Ceiling(total / (double)Math.Max(perPage, 1)),
    };

    public static object CartView(Cart cart, IReadOnlyDictionary<int, Product> products)
    {
        var totals = Pricing.Totals(cart, products);
        return new
        {
            cart.Token,
            cart.Currency,
            Items = cart.Items.Select(i => new
            {
                i.Key,
                i.ProductId,
                Name = products[i.ProductId].NameIn("en"),
                i.Quantity,
                UnitPrice = products[i.ProductId].Price,
                LineTotal = products[i.ProductId].Price * i.Quantity,
            }),
            Coupons = totals.Coupons.Select(c => new { c.Code, Discount = c.Amount }),
            Totals = new { totals.Subtotal, totals.Discount, totals.Shipping, Tax = 0m, totals.Total },
            cart.Customer,
            cart.ShippingAddress,
            ShippingMethod = cart.ShippingMethodId,
        };
    }

    /// <param name="publicBaseUrl">The shop's browser-facing origin; the order's page lives under it.</param>
    public static object OrderView(Order o, string publicBaseUrl) => new
    {
        o.Id,
        Number = $"GE-{o.Id}",
        Url = $"{publicBaseUrl.TrimEnd('/')}/orders/{o.Id}",
        o.Status,
        o.Currency,
        o.Totals.Total,
        o.CustomerId,
        o.CreatedAt,
        o.PaymentMethod,
        o.TransactionId,
        o.Shipment,
        Items = o.Items.Select(i => new { i.ProductId, i.Quantity }),
    };

    public static object PaymentView(PaymentAttempt attempt, string publicBaseUrl, string? returnUrl) => new
    {
        attempt.Result,
        OrderId = attempt.Order.Id,
        OrderStatus = attempt.Order.Status,
        attempt.TransactionId,
        attempt.Message,
        RedirectUrl = attempt.Result == "redirect"
            ? $"{publicBaseUrl}/pay/{attempt.Order.Id}{(returnUrl is null ? string.Empty : $"?return_url={Uri.EscapeDataString(returnUrl)}")}"
            : null,
    };

    public static object CustomerView(Customer c) => new { c.Id, c.Name, c.Email, c.Phone };

    public static object ChangeView(OrderChange c) => new { c.OrderId, c.Status, c.ChangedAt, Seq = c.Sequence };
}
