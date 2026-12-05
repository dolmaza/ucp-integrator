using UcpIntegrator.MockShop.Store;

namespace UcpIntegrator.MockShop.Orders;

internal static class OrderEndpoints
{
    private const int MaxChanges = 100;

    public static RouteGroupBuilder MapOrders(this RouteGroupBuilder api)
    {
        api.MapPost("/orders", (ShopStore store, NewOrder request) => store.PlaceOrder(request.CartToken).ToResult(Views.OrderView));

        api.MapGet("/orders/changes", (ShopStore store, long? since) =>
        {
            var changes = store.ChangesSince(since ?? 0, MaxChanges);
            return TypedResults.Ok(new
            {
                Changes = changes.Select(Views.ChangeView),
                NextSince = changes.Count > 0 ? changes[^1].Sequence : since ?? 0,
            });
        });

        api.MapGet("/orders/{id:int}", (ShopStore store, int id) => store.GetOrder(id).ToResult(Views.OrderView));

        api.MapPost("/orders/{id:int}/cancel", (ShopStore store, int id) => store.Cancel(id).ToResult(Views.OrderView));

        return api;
    }

    internal sealed record NewOrder(string CartToken);
}
