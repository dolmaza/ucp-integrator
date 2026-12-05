using Microsoft.Extensions.Options;
using UcpIntegrator.MockShop.Store;

namespace UcpIntegrator.MockShop.Orders;

internal static class OrderEndpoints
{
    private const int MaxChanges = 100;

    public static RouteGroupBuilder MapOrders(this RouteGroupBuilder api)
    {
        api.MapPost("/orders", (ShopStore store, IOptions<ShopOptions> options, NewOrder request) =>
            store.PlaceOrder(request.CartToken).ToResult(o => Views.OrderView(o, options.Value.PublicBaseUrl)));

        api.MapGet("/orders/changes", (ShopStore store, long? since) =>
        {
            var changes = store.ChangesSince(since ?? 0, MaxChanges);
            return TypedResults.Ok(new
            {
                Changes = changes.Select(Views.ChangeView),
                NextSince = changes.Count > 0 ? changes[^1].Sequence : since ?? 0,
            });
        });

        api.MapGet("/orders/{id:int}", (ShopStore store, IOptions<ShopOptions> options, int id) =>
            store.GetOrder(id).ToResult(o => Views.OrderView(o, options.Value.PublicBaseUrl)));

        api.MapPost("/orders/{id:int}/cancel", (ShopStore store, IOptions<ShopOptions> options, int id) =>
            store.Cancel(id).ToResult(o => Views.OrderView(o, options.Value.PublicBaseUrl)));

        return api;
    }

    internal sealed record NewOrder(string CartToken);
}
