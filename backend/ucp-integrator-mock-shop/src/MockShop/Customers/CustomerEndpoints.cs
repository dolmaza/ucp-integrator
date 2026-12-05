using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using UcpIntegrator.MockShop.Catalog;
using UcpIntegrator.MockShop.Store;

namespace UcpIntegrator.MockShop.Customers;

internal static class CustomerEndpoints
{
    public static RouteGroupBuilder MapCustomers(this RouteGroupBuilder api)
    {
        api.MapGet("/customers", (ShopStore store, string phone) =>
            TypedResults.Ok(new { Data = store.CustomersByPhone(phone).Select(Views.CustomerView) }));

        api.MapGet("/customers/{id:int}/addresses", (ShopStore store, int id) =>
            store.GetCustomer(id).ToResult(c => new { c.Addresses }));

        api.MapGet("/customers/{id:int}/payment-tokens", (ShopStore store, int id) =>
            store.GetCustomer(id).ToResult(c => new { Tokens = c.Cards }));

        api.MapGet("/customers/{id:int}/orders", (ShopStore store, IOptions<ShopOptions> options, int id, int? page, [FromQuery(Name = "per_page")] int? perPage) =>
        {
            var size = Math.Clamp(perPage ?? 20, 1, CatalogEndpoints.MaxPerPage);
            var number = Math.Max(page ?? 1, 1);
            var (items, total) = store.OrdersOf(id, number, size);
            return TypedResults.Ok(new { Data = items.Select(o => Views.OrderView(o, options.Value.PublicBaseUrl)), Meta = Views.PageView(number, size, total) });
        });

        return api;
    }
}
