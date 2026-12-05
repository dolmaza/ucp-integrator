using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using UcpIntegrator.MockShop.Store;

namespace UcpIntegrator.MockShop.Catalog;

internal static class CatalogEndpoints
{
    public const int MaxPerPage = 50;

    public static RouteGroupBuilder MapCatalog(this RouteGroupBuilder api)
    {
        // Not part of any platform API the connector maps: it lets tests move a price under an open checkout.
        api.MapPut("/products/{id:int}/price", (ShopStore store, IOptions<ShopOptions> options, int id, NewPrice request) =>
            store.SetPrice(id, request.Price).ToResult(p => Views.ProductView(p, null, options.Value.PublicBaseUrl)));

        api.MapGet("/products", (
            ShopStore store,
            IOptions<ShopOptions> options,
            string? q,
            string? category,
            string? lang,
            int? page,
            [FromQuery(Name = "per_page")] int? perPage) =>
        {
            var size = Math.Clamp(perPage ?? 20, 1, MaxPerPage);
            var number = Math.Max(page ?? 1, 1);
            var (items, total) = store.Search(q, category, number, size);
            return TypedResults.Ok(new
            {
                Data = items.Select(p => Views.ProductView(p, lang, options.Value.PublicBaseUrl)),
                Meta = Views.PageView(number, size, total),
            });
        });

        api.MapGet("/products/batch", (ShopStore store, IOptions<ShopOptions> options, string ids, string? lang) =>
        {
            var parsed = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(id => int.TryParse(id, out var n) ? n : -1);
            return TypedResults.Ok(new { Data = store.FindProducts(parsed).Select(p => Views.ProductView(p, lang, options.Value.PublicBaseUrl)) });
        });

        return api;
    }

    internal sealed record NewPrice(decimal Price);
}
