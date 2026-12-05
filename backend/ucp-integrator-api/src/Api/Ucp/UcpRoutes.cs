using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Api.Ucp;

/// <summary>The operations of the shopping service, shared by its REST and MCP bindings; each named as its MCP tool.</summary>
internal static class UcpRoutes
{
    public static readonly UcpRoute SearchCatalog = new(C.CatalogSearch, Idempotent: false, "search_catalog");
    public static readonly UcpRoute LookupCatalog = new(C.CatalogLookup, Idempotent: false, "lookup_catalog");
    public static readonly UcpRoute GetProduct = new(C.CatalogLookup, Idempotent: false, "get_product");
    public static readonly UcpRoute CreateCart = new(C.Cart, Idempotent: true, "create_cart");
    public static readonly UcpRoute GetCart = new(C.Cart, Idempotent: false, "get_cart");
    public static readonly UcpRoute UpdateCart = new(C.Cart, Idempotent: true, "update_cart");
    public static readonly UcpRoute CancelCart = new(C.Cart, Idempotent: true, "cancel_cart");
    public static readonly UcpRoute CreateCheckout = new(C.Checkout, Idempotent: true, "create_checkout");
    public static readonly UcpRoute GetCheckout = new(C.Checkout, Idempotent: false, "get_checkout");
    public static readonly UcpRoute UpdateCheckout = new(C.Checkout, Idempotent: true, "update_checkout");
    public static readonly UcpRoute CompleteCheckout = new(C.Checkout, Idempotent: true, "complete_checkout");
    public static readonly UcpRoute CancelCheckout = new(C.Checkout, Idempotent: true, "cancel_checkout");
    public static readonly UcpRoute GetOrder = new(C.Order, Idempotent: false, "get_order");
}
