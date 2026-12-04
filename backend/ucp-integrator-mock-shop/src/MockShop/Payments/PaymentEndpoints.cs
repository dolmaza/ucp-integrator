using Microsoft.Extensions.Options;
using UcpIntegrator.MockShop.Store;

namespace UcpIntegrator.MockShop.Payments;

internal static class PaymentEndpoints
{
    public static RouteGroupBuilder MapPayments(this RouteGroupBuilder api)
    {
        api.MapPost("/orders/{id:int}/payments", (ShopStore store, IOptions<ShopOptions> options, int id, PaymentRequest request) =>
            store.Pay(id, request.Method, request.Token).ToResult(a => Views.PaymentView(a, options.Value.PublicBaseUrl, request.ReturnUrl)));

        api.MapPost("/orders/{id:int}/payments/saved", (ShopStore store, IOptions<ShopOptions> options, int id, SavedCardPayment request) =>
            store.PayWithSavedCard(id, request.TokenId).ToResult(a => Views.PaymentView(a, options.Value.PublicBaseUrl, null)));

        return api;
    }

    /// <param name="Method">card (hosted page), wallet (token; <c>tok_declined</c> is declined) or cod.</param>
    internal sealed record PaymentRequest(string Method, string? Token, string? ReturnUrl);

    internal sealed record SavedCardPayment(string TokenId);
}
