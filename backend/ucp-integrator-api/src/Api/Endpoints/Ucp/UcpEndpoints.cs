using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Ucp;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Carts.Commands.CancelCart;
using UcpIntegrator.Application.Carts.Commands.CreateCart;
using UcpIntegrator.Application.Carts.Commands.UpdateCart;
using UcpIntegrator.Application.Carts.Queries.GetCart;
using UcpIntegrator.Application.Catalog.Queries.GetProduct;
using UcpIntegrator.Application.Catalog.Queries.LookupCatalog;
using UcpIntegrator.Application.Catalog.Queries.SearchCatalog;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Checkout.Commands.CancelCheckout;
using UcpIntegrator.Application.Checkout.Commands.CompleteCheckout;
using UcpIntegrator.Application.Checkout.Commands.ReturnFromPayment;
using UcpIntegrator.Application.Checkout.Commands.CreateCheckout;
using UcpIntegrator.Application.Checkout.Commands.UpdateCheckout;
using UcpIntegrator.Application.Checkout.Queries.GetCheckout;
using UcpIntegrator.Application.Orders.Queries.GetOrder;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Order;
using UcpIntegrator.Application.Ucp.Profile;

namespace UcpIntegrator.Api.Endpoints.Ucp;

/// <summary>
/// The UCP shopping service over REST (services/shopping/rest.openapi.json). Every call is bound to the agent profile
/// that opened the session; <see cref="McpEndpoints"/> serves the same operations as MCP tools.
/// </summary>
internal sealed class UcpEndpoints : IEndpointGroup
{

    public void Map(IEndpointRouteBuilder app)
    {
        var ucp = app.MapGroup(BusinessProfileBuilder.RestPath).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Ucp).ExcludeFromDescription();

        app.MapGet(PaymentReturnPath + "/{id}", async (HttpContext http, string id, ICommandHandler<ReturnFromPaymentCommand, string?> handler, CancellationToken ct) =>
            {
                var next = await handler.HandleAsync(new ReturnFromPaymentCommand(id), ct);
                // An order the platform gave no page has this page as its permalink: answer it here, not by redirecting to itself.
                return next.IsSuccess && Uri.TryCreate(next.Value, UriKind.Absolute, out var url) && url.Scheme is "http" or "https"
                       && !string.Equals(url.AbsolutePath, http.Request.PathBase + http.Request.Path, StringComparison.Ordinal)
                    ? Results.Redirect(url.AbsoluteUri)
                    : Results.Content("<!doctype html><p>Thank you. You can return to your assistant.</p>", "text/html");
            })
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.PaymentReturn)
            .ExcludeFromDescription();

        ucp.MapPost("/catalog/search", (HttpContext http, UcpPipeline pipeline, IQueryHandler<SearchCatalogQuery, UcpOutcome<CatalogSearchResponse>> handler) =>
            pipeline.RunAsync<CatalogSearchRequest, CatalogSearchResponse>(http, UcpRoutes.SearchCatalog, (s, body, ct) => handler.HandleAsync(new(s, body), ct)));
        ucp.MapPost("/catalog/lookup", (HttpContext http, UcpPipeline pipeline, IQueryHandler<LookupCatalogQuery, UcpOutcome<CatalogLookupResponse>> handler) =>
            pipeline.RunAsync<CatalogLookupRequest, CatalogLookupResponse>(http, UcpRoutes.LookupCatalog, (s, body, ct) => handler.HandleAsync(new(s, body), ct)));
        ucp.MapPost("/catalog/product", (HttpContext http, UcpPipeline pipeline, IQueryHandler<GetProductQuery, UcpOutcome<GetProductResponse>> handler) =>
            pipeline.RunAsync<GetProductRequest, GetProductResponse>(http, UcpRoutes.GetProduct, (s, body, ct) => handler.HandleAsync(new(s, body), ct)));

        const string carts = "/carts";
        ucp.MapPost(carts, (HttpContext http, UcpPipeline pipeline, ICommandHandler<CreateCartCommand, UcpOutcome<CartResponse>> handler) =>
            pipeline.RunAsync<CartRequest, CartResponse>(
                http, UcpRoutes.CreateCart, (s, body, ct) => handler.HandleAsync(new(s, body), ct), cart => Location(http, $"{carts}/{cart.Id}")));
        ucp.MapGet(carts + "/{id}", (string id, HttpContext http, UcpPipeline pipeline, IQueryHandler<GetCartQuery, UcpOutcome<CartResponse>> handler) =>
            pipeline.RunAsync<CartResponse>(http, UcpRoutes.GetCart, (s, _, ct) => handler.HandleAsync(new(s, id), ct)));
        ucp.MapPut(carts + "/{id}", (string id, HttpContext http, UcpPipeline pipeline, ICommandHandler<UpdateCartCommand, UcpOutcome<CartResponse>> handler) =>
            pipeline.RunAsync<CartRequest, CartResponse>(http, UcpRoutes.UpdateCart, (s, body, ct) => handler.HandleAsync(new(s, id, body), ct)));
        ucp.MapPost(carts + "/{id}/cancel", (string id, HttpContext http, UcpPipeline pipeline, ICommandHandler<CancelCartCommand, UcpOutcome<CartResponse>> handler) =>
            pipeline.RunAsync<CartResponse>(http, UcpRoutes.CancelCart, (s, _, ct) => handler.HandleAsync(new(s, id), ct)));

        const string checkouts = "/checkout-sessions";
        ucp.MapPost(checkouts, (HttpContext http, UcpPipeline pipeline, ICommandHandler<CreateCheckoutCommand, UcpOutcome<CheckoutResponse>> handler) =>
            pipeline.RunAsync<CheckoutRequest, CheckoutResponse>(
                http, UcpRoutes.CreateCheckout, (s, body, ct) => handler.HandleAsync(new(s, body), ct), checkout => Location(http, $"{checkouts}/{checkout.Id}")));
        ucp.MapGet(checkouts + "/{id}", (string id, HttpContext http, UcpPipeline pipeline, IQueryHandler<GetCheckoutQuery, UcpOutcome<CheckoutResponse>> handler) =>
            pipeline.RunAsync<CheckoutResponse>(http, UcpRoutes.GetCheckout, (s, _, ct) => handler.HandleAsync(new(s, id), ct)));
        ucp.MapPut(checkouts + "/{id}", (string id, HttpContext http, UcpPipeline pipeline, ICommandHandler<UpdateCheckoutCommand, UcpOutcome<CheckoutResponse>> handler) =>
            pipeline.RunAsync<CheckoutRequest, CheckoutResponse>(http, UcpRoutes.UpdateCheckout, (s, body, ct) => handler.HandleAsync(new(s, id, body), ct)));
        ucp.MapPost(checkouts + "/{id}/complete", (string id, HttpContext http, UcpPipeline pipeline, IOptions<UcpOptions> options,
                ICommandHandler<CompleteCheckoutCommand, UcpOutcome<CheckoutResponse>> handler) =>
            pipeline.RunAsync<CompleteCheckoutRequest, CheckoutResponse>(
                http, UcpRoutes.CompleteCheckout, (s, body, ct) => handler.HandleAsync(new(s, id, body, PaymentReturnUrl(http, options.Value, id)), ct)));
        ucp.MapPost(checkouts + "/{id}/cancel", (string id, HttpContext http, UcpPipeline pipeline, ICommandHandler<CancelCheckoutCommand, UcpOutcome<CheckoutResponse>> handler) =>
            pipeline.RunAsync<CheckoutResponse>(http, UcpRoutes.CancelCheckout, (s, _, ct) => handler.HandleAsync(new(s, id), ct)));

        ucp.MapGet("/orders/{id}", (string id, HttpContext http, UcpPipeline pipeline, IQueryHandler<GetOrderQuery, UcpOutcome<OrderResponse>> handler) =>
            pipeline.RunAsync<OrderResponse>(http, UcpRoutes.GetOrder, (s, _, ct) => handler.HandleAsync(new(s, id), ct)));
    }

    /// <summary>The buyer's way back from a platform payment page; public, as a browser follows it.</summary>
    public const string PaymentReturnPath = GatewayRoutes.PaymentReturnPath;

    internal static string PaymentReturnUrl(HttpContext http, UcpOptions options, string id)
    {
        var origin = string.IsNullOrWhiteSpace(options.PublicBaseUrl) ? $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}" : options.PublicBaseUrl;
        return $"{origin.TrimEnd('/')}{PaymentReturnPath}/{Uri.EscapeDataString(id)}";
    }

    private static string Location(HttpContext http, string path) => $"{http.Request.PathBase}{BusinessProfileBuilder.RestPath}{path}";
}
