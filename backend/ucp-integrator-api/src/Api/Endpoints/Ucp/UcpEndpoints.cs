using UcpIntegrator.Api.Ucp;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Carts.Commands.CancelCart;
using UcpIntegrator.Application.Carts.Commands.CreateCart;
using UcpIntegrator.Application.Carts.Commands.UpdateCart;
using UcpIntegrator.Application.Carts.Queries.GetCart;
using UcpIntegrator.Application.Catalog.Queries.GetProduct;
using UcpIntegrator.Application.Catalog.Queries.LookupCatalog;
using UcpIntegrator.Application.Catalog.Queries.SearchCatalog;
using UcpIntegrator.Application.Checkout.Commands.CancelCheckout;
using UcpIntegrator.Application.Checkout.Commands.CreateCheckout;
using UcpIntegrator.Application.Checkout.Commands.UpdateCheckout;
using UcpIntegrator.Application.Checkout.Queries.GetCheckout;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Profile;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Api.Endpoints.Ucp;

/// <summary>
/// The UCP shopping service over REST (services/shopping/rest.openapi.json). Agents are anonymous until agent
/// authentication arrives (PLAN Phase 4); every call is still bound to the agent profile that opened the session.
/// Complete Checkout arrives with the payment paths (PLAN Phase 5).
/// </summary>
internal sealed class UcpEndpoints : IEndpointGroup
{
    private static readonly UcpRoute Search = new(C.CatalogSearch, Idempotent: false);
    private static readonly UcpRoute Lookup = new(C.CatalogLookup, Idempotent: false);
    private static readonly UcpRoute CartRead = new(C.Cart, Idempotent: false);
    private static readonly UcpRoute CartWrite = new(C.Cart, Idempotent: true);
    private static readonly UcpRoute CheckoutRead = new(C.Checkout, Idempotent: false);
    private static readonly UcpRoute CheckoutWrite = new(C.Checkout, Idempotent: true);

    public void Map(IEndpointRouteBuilder app)
    {
        var ucp = app.MapGroup(BusinessProfileBuilder.RestPath).AllowAnonymous().ExcludeFromDescription();

        ucp.MapPost("/catalog/search", (HttpContext http, UcpPipeline pipeline, IQueryHandler<SearchCatalogQuery, UcpOutcome<CatalogSearchResponse>> handler) =>
            pipeline.RunAsync<CatalogSearchRequest, CatalogSearchResponse>(http, Search, (s, body, ct) => handler.HandleAsync(new(s, body), ct)));
        ucp.MapPost("/catalog/lookup", (HttpContext http, UcpPipeline pipeline, IQueryHandler<LookupCatalogQuery, UcpOutcome<CatalogLookupResponse>> handler) =>
            pipeline.RunAsync<CatalogLookupRequest, CatalogLookupResponse>(http, Lookup, (s, body, ct) => handler.HandleAsync(new(s, body), ct)));
        ucp.MapPost("/catalog/product", (HttpContext http, UcpPipeline pipeline, IQueryHandler<GetProductQuery, UcpOutcome<GetProductResponse>> handler) =>
            pipeline.RunAsync<GetProductRequest, GetProductResponse>(http, Lookup, (s, body, ct) => handler.HandleAsync(new(s, body), ct)));

        const string carts = "/carts";
        ucp.MapPost(carts, (HttpContext http, UcpPipeline pipeline, ICommandHandler<CreateCartCommand, UcpOutcome<CartResponse>> handler) =>
            pipeline.RunAsync<CartRequest, CartResponse>(
                http, CartWrite, (s, body, ct) => handler.HandleAsync(new(s, body), ct), cart => Location(http, $"{carts}/{cart.Id}")));
        ucp.MapGet(carts + "/{id}", (string id, HttpContext http, UcpPipeline pipeline, IQueryHandler<GetCartQuery, UcpOutcome<CartResponse>> handler) =>
            pipeline.RunAsync<CartResponse>(http, CartRead, (s, _, ct) => handler.HandleAsync(new(s, id), ct)));
        ucp.MapPut(carts + "/{id}", (string id, HttpContext http, UcpPipeline pipeline, ICommandHandler<UpdateCartCommand, UcpOutcome<CartResponse>> handler) =>
            pipeline.RunAsync<CartRequest, CartResponse>(http, CartWrite, (s, body, ct) => handler.HandleAsync(new(s, id, body), ct)));
        ucp.MapPost(carts + "/{id}/cancel", (string id, HttpContext http, UcpPipeline pipeline, ICommandHandler<CancelCartCommand, UcpOutcome<CartResponse>> handler) =>
            pipeline.RunAsync<CartResponse>(http, CartWrite, (s, _, ct) => handler.HandleAsync(new(s, id), ct)));

        const string checkouts = "/checkout-sessions";
        ucp.MapPost(checkouts, (HttpContext http, UcpPipeline pipeline, ICommandHandler<CreateCheckoutCommand, UcpOutcome<CheckoutResponse>> handler) =>
            pipeline.RunAsync<CheckoutRequest, CheckoutResponse>(
                http, CheckoutWrite, (s, body, ct) => handler.HandleAsync(new(s, body), ct), checkout => Location(http, $"{checkouts}/{checkout.Id}")));
        ucp.MapGet(checkouts + "/{id}", (string id, HttpContext http, UcpPipeline pipeline, IQueryHandler<GetCheckoutQuery, UcpOutcome<CheckoutResponse>> handler) =>
            pipeline.RunAsync<CheckoutResponse>(http, CheckoutRead, (s, _, ct) => handler.HandleAsync(new(s, id), ct)));
        ucp.MapPut(checkouts + "/{id}", (string id, HttpContext http, UcpPipeline pipeline, ICommandHandler<UpdateCheckoutCommand, UcpOutcome<CheckoutResponse>> handler) =>
            pipeline.RunAsync<CheckoutRequest, CheckoutResponse>(http, CheckoutWrite, (s, body, ct) => handler.HandleAsync(new(s, id, body), ct)));
        ucp.MapPost(checkouts + "/{id}/cancel", (string id, HttpContext http, UcpPipeline pipeline, ICommandHandler<CancelCheckoutCommand, UcpOutcome<CheckoutResponse>> handler) =>
            pipeline.RunAsync<CheckoutResponse>(http, CheckoutWrite, (s, _, ct) => handler.HandleAsync(new(s, id), ct)));
    }

    private static string Location(HttpContext http, string path) => $"{http.Request.PathBase}{BusinessProfileBuilder.RestPath}{path}";
}
