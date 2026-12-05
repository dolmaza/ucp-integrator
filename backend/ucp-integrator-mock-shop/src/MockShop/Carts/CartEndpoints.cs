using UcpIntegrator.MockShop.Customers;
using UcpIntegrator.MockShop.Store;

namespace UcpIntegrator.MockShop.Carts;

internal static class CartEndpoints
{
    public static RouteGroupBuilder MapCarts(this RouteGroupBuilder api)
    {
        api.MapPost("/carts", (ShopStore store, NewCart request) =>
            TypedResults.Ok(Views.CartView(store.CreateCart(request.Currency ?? "GEL"), store.Products)));

        api.MapGet("/carts/{token}", (ShopStore store, string token) =>
            store.GetCart(token).ToResult(c => Views.CartView(c, store.Products)));

        api.MapPut("/carts/{token}/items", (ShopStore store, string token, CartItems request) =>
            store.SetItems(token, [.. request.Items.Select(i => (i.ProductId, i.Quantity))]).ToResult(c => Views.CartView(c, store.Products)));

        api.MapPut("/carts/{token}/customer", (ShopStore store, string token, CartCustomer request) =>
            store.SetCustomer(token, request).ToResult(c => Views.CartView(c, store.Products)));

        api.MapPut("/carts/{token}/shipping-address", (ShopStore store, string token, Address request) =>
            store.SetShippingAddress(token, request).ToResult(c => Views.CartView(c, store.Products)));

        api.MapGet("/carts/{token}/shipping-methods", (ShopStore store, string token) =>
            store.GetCart(token).ToResult(c => new { Methods = Pricing.MethodsFor(c) }));

        api.MapPut("/carts/{token}/shipping-method", (ShopStore store, string token, ShippingChoice request) =>
            store.SetShippingMethod(token, request.MethodId).ToResult(c => Views.CartView(c, store.Products)));

        api.MapPost("/carts/{token}/coupons", (ShopStore store, string token, CouponCodes request) =>
            store.SetCoupons(token, request.Codes).ToResult(c => Views.CartView(c, store.Products)));

        return api;
    }

    internal sealed record NewCart(string? Currency);

    internal sealed record CartItems(IReadOnlyList<CartItemRequest> Items);

    internal sealed record CartItemRequest(int ProductId, int Quantity);

    internal sealed record ShippingChoice(string MethodId);

    internal sealed record CouponCodes(IReadOnlyList<string> Codes);
}
