using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using UcpIntegrator.Api.Endpoints.Ucp;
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
using UcpIntegrator.Application.Checkout.Commands.CompleteCheckout;
using UcpIntegrator.Application.Checkout.Commands.CreateCheckout;
using UcpIntegrator.Application.Checkout.Commands.UpdateCheckout;
using UcpIntegrator.Application.Checkout.Queries.GetCheckout;
using UcpIntegrator.Application.Orders.Queries.GetOrder;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Order;

namespace UcpIntegrator.Api.Mcp;

/// <summary>One <c>tools/call</c>, its arguments already checked against the tool.</summary>
internal sealed record McpToolCall(UcpPipeline Pipeline, UcpCall Call, string? Id, HttpContext Http)
{
    public T Handler<T>()
        where T : notnull => Http.RequestServices.GetRequiredService<T>();

    public CancellationToken Aborted => Http.RequestAborted;
}

/// <summary>
/// A UCP shopping operation as an MCP tool (services/shopping/mcp.openrpc.json): its name, the argument carrying the
/// operation's payload, whether it addresses a resource by <c>id</c>, and the same Application handler REST calls.
/// </summary>
/// <param name="Payload">The argument holding the operation's body (<c>checkout</c>, <c>cart</c>, <c>catalog</c>), if it takes one.</param>
/// <param name="RequiresIdempotencyKey">
/// <c>meta["idempotency-key"]</c> is mandatory: on every state-changing tool. The OpenRPC binding requires it on
/// complete and cancel only; the gateway asks for it on create and update too, as REST does, because the key is
/// UCP's replay protection (ADR-0012). The tool's input schema says so.
/// </param>
internal sealed record UcpTool(
    string Name,
    string Title,
    string Description,
    UcpRoute Route,
    string? Payload,
    string? PayloadSchema,
    bool TakesId,
    bool RequiresIdempotencyKey,
    string ResultSchema,
    Func<McpToolCall, Task<UcpHttpResponse>> Invoke)
{
    public bool ReadOnly => !Route.Idempotent;

    /// <summary>
    /// Updates replace the resource whole and cancels end it, so either can remove what was there (MCP <c>destructiveHint</c>).
    /// </summary>
    public bool Destructive => Name.StartsWith("update_", StringComparison.Ordinal) || Name.StartsWith("cancel_", StringComparison.Ordinal);

    /// <summary>
    /// Repeating the same call has no further effect (MCP <c>idempotentHint</c>): reads, full replacements and cancels.
    /// Creates and complete are not: without the same <c>idempotency-key</c> a repeat makes another resource or attempt.
    /// </summary>
    public bool Idempotent => ReadOnly || Destructive;

    /// <summary>The tool's entry in <c>tools/list</c>.</summary>
    public JsonObject Definition()
    {
        var agent = new JsonObject
        {
            ["type"] = "object",
            ["description"] = "The calling platform. Maps to the UCP-Agent header.",
            ["properties"] = new JsonObject
            {
                ["profile"] = new JsonObject { ["type"] = "string", ["format"] = "uri", ["description"] = "URL of the platform's UCP profile." },
            },
            ["required"] = new JsonArray("profile"),
        };
        var meta = new JsonObject
        {
            ["type"] = "object",
            ["description"] = "UCP request metadata.",
            ["properties"] = new JsonObject
            {
                ["ucp-agent"] = agent,
                ["idempotency-key"] = new JsonObject
                {
                    ["type"] = "string",
                    ["description"] = "Unique key for retry safety (a UUID). Maps to the Idempotency-Key header.",
                },
            },
            ["required"] = RequiresIdempotencyKey ? new JsonArray("ucp-agent", "idempotency-key") : new JsonArray("ucp-agent"),
        };

        var properties = new JsonObject { ["meta"] = meta };
        var required = new JsonArray("meta");
        if (TakesId)
        {
            properties["id"] = new JsonObject { ["type"] = "string", ["description"] = "The identifier of the resource." };
            required.Add("id");
        }

        if (Payload is not null)
        {
            properties[Payload] = new JsonObject
            {
                ["type"] = "object",
                ["description"] = $"The UCP {Payload} payload, as defined by {UcpProtocol.SchemaUrl(PayloadSchema!)}.",
            };
            required.Add(Payload);
        }

        return new JsonObject
        {
            ["name"] = Name,
            ["title"] = Title,
            ["description"] = Description,
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = required,
            },
            ["outputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["description"] = $"The UCP response ({UcpProtocol.SchemaUrl(ResultSchema)}) or a UCP error_response carrying messages.",
            },
            ["annotations"] = new JsonObject
            {
                ["readOnlyHint"] = ReadOnly,
                ["destructiveHint"] = Destructive,
                ["idempotentHint"] = Idempotent,
                ["openWorldHint"] = false,
            },
        };
    }
}

/// <summary>The tools this gateway serves, one per operation of the shopping service's MCP binding.</summary>
internal static class UcpTools
{
    private const string CheckoutSchema = "schemas/shopping/checkout.json";
    private const string CartSchema = "schemas/shopping/cart.json";
    private const string OrderSchema = "schemas/shopping/order.json";
    private const string Search = "schemas/shopping/catalog_search.json#/$defs/search_request";
    private const string SearchResult = "schemas/shopping/catalog_search.json#/$defs/search_response";
    private const string Lookup = "schemas/shopping/catalog_lookup.json#/$defs/lookup_request";
    private const string LookupResult = "schemas/shopping/catalog_lookup.json#/$defs/lookup_response";
    private const string Product = "schemas/shopping/catalog_lookup.json#/$defs/get_product_request";
    private const string ProductResult = "schemas/shopping/catalog_lookup.json#/$defs/get_product_response";

    public static IReadOnlyList<UcpTool> All { get; } =
    [
        new("search_catalog", "Search catalog", "Search for products using query text, filters, and pagination.",
            UcpRoutes.SearchCatalog, "catalog", Search, TakesId: false, RequiresIdempotencyKey: false, SearchResult,
            c => c.Pipeline.ProcessAsync<CatalogSearchRequest, CatalogSearchResponse>(c.Call, UcpRoutes.SearchCatalog, hasBody: true,
                (s, body, ct) => c.Handler<IQueryHandler<SearchCatalogQuery, UcpOutcome<CatalogSearchResponse>>>().HandleAsync(new(s, body), ct),
                null, c.Aborted)),
        new("lookup_catalog", "Look up products", "Batch lookup of products or variants by identifier.",
            UcpRoutes.LookupCatalog, "catalog", Lookup, TakesId: false, RequiresIdempotencyKey: false, LookupResult,
            c => c.Pipeline.ProcessAsync<CatalogLookupRequest, CatalogLookupResponse>(c.Call, UcpRoutes.LookupCatalog, hasBody: true,
                (s, body, ct) => c.Handler<IQueryHandler<LookupCatalogQuery, UcpOutcome<CatalogLookupResponse>>>().HandleAsync(new(s, body), ct),
                null, c.Aborted)),
        new("get_product", "Get product details", "Retrieve complete product detail by identifier with optional option selection.",
            UcpRoutes.GetProduct, "catalog", Product, TakesId: false, RequiresIdempotencyKey: false, ProductResult,
            c => c.Pipeline.ProcessAsync<GetProductRequest, GetProductResponse>(c.Call, UcpRoutes.GetProduct, hasBody: true,
                (s, body, ct) => c.Handler<IQueryHandler<GetProductQuery, UcpOutcome<GetProductResponse>>>().HandleAsync(new(s, body), ct),
                null, c.Aborted)),

        new("create_cart", "Create a cart", "Create a new cart session.",
            UcpRoutes.CreateCart, "cart", CartSchema, TakesId: false, RequiresIdempotencyKey: true, CartSchema,
            c => c.Pipeline.ProcessAsync<CartRequest, CartResponse>(c.Call, UcpRoutes.CreateCart, hasBody: true,
                (s, body, ct) => c.Handler<ICommandHandler<CreateCartCommand, UcpOutcome<CartResponse>>>().HandleAsync(new(s, body), ct),
                null, c.Aborted)),
        new("get_cart", "Get cart", "Get the current state of a cart.",
            UcpRoutes.GetCart, null, null, TakesId: true, RequiresIdempotencyKey: false, CartSchema,
            c => c.Pipeline.ProcessAsync<object, CartResponse>(c.Call, UcpRoutes.GetCart, hasBody: false,
                (s, _, ct) => c.Handler<IQueryHandler<GetCartQuery, UcpOutcome<CartResponse>>>().HandleAsync(new(s, c.Id!), ct),
                null, c.Aborted)),
        new("update_cart", "Update cart", "Replace the cart's contents.",
            UcpRoutes.UpdateCart, "cart", CartSchema, TakesId: true, RequiresIdempotencyKey: true, CartSchema,
            c => c.Pipeline.ProcessAsync<CartRequest, CartResponse>(c.Call, UcpRoutes.UpdateCart, hasBody: true,
                (s, body, ct) => c.Handler<ICommandHandler<UpdateCartCommand, UcpOutcome<CartResponse>>>().HandleAsync(new(s, c.Id!, body), ct),
                null, c.Aborted)),
        new("cancel_cart", "Cancel cart", "Cancel a cart.",
            UcpRoutes.CancelCart, null, null, TakesId: true, RequiresIdempotencyKey: true, CartSchema,
            c => c.Pipeline.ProcessAsync<object, CartResponse>(c.Call, UcpRoutes.CancelCart, hasBody: false,
                (s, _, ct) => c.Handler<ICommandHandler<CancelCartCommand, UcpOutcome<CartResponse>>>().HandleAsync(new(s, c.Id!), ct),
                null, c.Aborted)),

        new("create_checkout", "Create a checkout", "Create a new checkout session.",
            UcpRoutes.CreateCheckout, "checkout", CheckoutSchema, TakesId: false, RequiresIdempotencyKey: true, CheckoutSchema,
            c => c.Pipeline.ProcessAsync<CheckoutRequest, CheckoutResponse>(c.Call, UcpRoutes.CreateCheckout, hasBody: true,
                (s, body, ct) => c.Handler<ICommandHandler<CreateCheckoutCommand, UcpOutcome<CheckoutResponse>>>().HandleAsync(new(s, body), ct),
                null, c.Aborted)),
        new("get_checkout", "Get checkout", "Get the current state of a checkout session.",
            UcpRoutes.GetCheckout, null, null, TakesId: true, RequiresIdempotencyKey: false, CheckoutSchema,
            c => c.Pipeline.ProcessAsync<object, CheckoutResponse>(c.Call, UcpRoutes.GetCheckout, hasBody: false,
                (s, _, ct) => c.Handler<IQueryHandler<GetCheckoutQuery, UcpOutcome<CheckoutResponse>>>().HandleAsync(new(s, c.Id!), ct),
                null, c.Aborted)),
        new("update_checkout", "Update checkout",
            "Update Checkout is a full replacement operation. It is not permitted while the checkout is complete_in_progress.",
            UcpRoutes.UpdateCheckout, "checkout", CheckoutSchema, TakesId: true, RequiresIdempotencyKey: true, CheckoutSchema,
            c => c.Pipeline.ProcessAsync<CheckoutRequest, CheckoutResponse>(c.Call, UcpRoutes.UpdateCheckout, hasBody: true,
                (s, body, ct) => c.Handler<ICommandHandler<UpdateCheckoutCommand, UcpOutcome<CheckoutResponse>>>().HandleAsync(new(s, c.Id!, body), ct),
                null, c.Aborted)),
        new("complete_checkout", "Complete checkout and place order", "Complete the checkout with the buyer's payment and mandate, and place the order.",
            UcpRoutes.CompleteCheckout, "checkout", CheckoutSchema, TakesId: true, RequiresIdempotencyKey: true, CheckoutSchema,
            c =>
            {
                var returnUrl = UcpEndpoints.PaymentReturnUrl(c.Http, c.Handler<IOptions<UcpOptions>>().Value, c.Id!);
                return c.Pipeline.ProcessAsync<CompleteCheckoutRequest, CheckoutResponse>(c.Call, UcpRoutes.CompleteCheckout, hasBody: true,
                    (s, body, ct) => c.Handler<ICommandHandler<CompleteCheckoutCommand, UcpOutcome<CheckoutResponse>>>()
                        .HandleAsync(new(s, c.Id!, body, returnUrl), ct),
                    null, c.Aborted);
            }),
        new("cancel_checkout", "Cancel checkout", "Cancel a checkout session, and its pending order if one was placed.",
            UcpRoutes.CancelCheckout, null, null, TakesId: true, RequiresIdempotencyKey: true, CheckoutSchema,
            c => c.Pipeline.ProcessAsync<object, CheckoutResponse>(c.Call, UcpRoutes.CancelCheckout, hasBody: false,
                (s, _, ct) => c.Handler<ICommandHandler<CancelCheckoutCommand, UcpOutcome<CheckoutResponse>>>().HandleAsync(new(s, c.Id!), ct),
                null, c.Aborted)),

        new("get_order", "Get order", "Get the current state of an order as a current-state snapshot.",
            UcpRoutes.GetOrder, null, null, TakesId: true, RequiresIdempotencyKey: false, OrderSchema,
            c => c.Pipeline.ProcessAsync<object, OrderResponse>(c.Call, UcpRoutes.GetOrder, hasBody: false,
                (s, _, ct) => c.Handler<IQueryHandler<GetOrderQuery, UcpOutcome<OrderResponse>>>().HandleAsync(new(s, c.Id!), ct),
                null, c.Aborted)),
    ];

    private static readonly Dictionary<string, UcpTool> ByName = All.ToDictionary(t => t.Name, StringComparer.Ordinal);

    public static UcpTool? Find(string name) => ByName.GetValueOrDefault(name);
}
