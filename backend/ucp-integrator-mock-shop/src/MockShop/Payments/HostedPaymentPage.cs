using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Mvc;
using UcpIntegrator.MockShop.Store;

namespace UcpIntegrator.MockShop.Payments;

/// <summary>Stands in for a PSP's hosted card page: the shopper approves or declines, then is sent back.</summary>
internal static class HostedPaymentPage
{
    public static IEndpointRouteBuilder MapHostedPaymentPage(this IEndpointRouteBuilder app)
    {
        app.MapGet("/pay/{id:int}", (ShopStore store, int id, [FromQuery(Name = "return_url")] string? returnUrl) =>
        {
            var found = store.GetOrder(id);
            if (found.Error is { } error)
            {
                return error.ToResult();
            }

            var order = found.Value!;
            var total = order.Totals.Total.ToString("0.00", CultureInfo.InvariantCulture);
            return Results.Content(
                $$"""
                <!doctype html>
                <html lang="en"><head><meta charset="utf-8"><title>Pay order GE-{{order.Id}}</title></head>
                <body style="font-family:system-ui;max-width:28rem;margin:4rem auto">
                  <h1>Mock card payment</h1>
                  <p>Order GE-{{order.Id}}: {{total}} {{order.Currency}} ({{WebUtility.HtmlEncode(order.Status)}})</p>
                  <form method="post">
                    <input type="hidden" name="return_url" value="{{WebUtility.HtmlEncode(returnUrl ?? string.Empty)}}">
                    <button name="outcome" value="approve">Approve payment</button>
                    <button name="outcome" value="later">Pay by bank transfer</button>
                    <button name="outcome" value="decline">Decline</button>
                  </form>
                </body></html>
                """,
                "text/html");
        });

        // The buyer's view of an order: what an order confirmation's permalink_url opens.
        app.MapGet("/orders/{id:int}", (ShopStore store, int id) =>
        {
            var found = store.GetOrder(id);
            if (found.Error is { } error)
            {
                return error.ToResult();
            }

            var order = found.Value!;
            var total = order.Totals.Total.ToString("0.00", CultureInfo.InvariantCulture);
            return Results.Content(
                $$"""
                <!doctype html>
                <html lang="en"><head><meta charset="utf-8"><title>Order GE-{{order.Id}}</title></head>
                <body style="font-family:system-ui;max-width:28rem;margin:4rem auto">
                  <h1>Order GE-{{order.Id}}</h1>
                  <p>{{total}} {{order.Currency}}, {{WebUtility.HtmlEncode(order.Status)}}</p>
                </body></html>
                """,
                "text/html");
        });

        app.MapPost("/pay/{id:int}", (ShopStore store, int id, HttpRequest request) =>
        {
            var form = request.Form;
            var result = store.CompleteHostedPayment(id, form["outcome"].ToString());
            if (result.Error is { } error)
            {
                return error.ToResult();
            }

            return Uri.TryCreate(form["return_url"], UriKind.Absolute, out var back) && back.Scheme is "http" or "https"
                ? Results.Redirect(back.ToString())
                : Results.Content($"<p>Order GE-{id} is now {WebUtility.HtmlEncode(result.Value!.Status)}.</p>", "text/html");
        }).DisableAntiforgery();

        return app;
    }
}
