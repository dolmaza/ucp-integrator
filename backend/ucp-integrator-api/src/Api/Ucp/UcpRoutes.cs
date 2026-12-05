using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Api.Ucp;

/// <summary>The operations of the shopping service, shared by its REST and MCP bindings.</summary>
internal static class UcpRoutes
{
    public static readonly UcpRoute Search = new(C.CatalogSearch, Idempotent: false);
    public static readonly UcpRoute Lookup = new(C.CatalogLookup, Idempotent: false);
    public static readonly UcpRoute CartRead = new(C.Cart, Idempotent: false);
    public static readonly UcpRoute CartWrite = new(C.Cart, Idempotent: true);
    public static readonly UcpRoute CheckoutRead = new(C.Checkout, Idempotent: false);
    public static readonly UcpRoute CheckoutWrite = new(C.Checkout, Idempotent: true);
    public static readonly UcpRoute OrderRead = new(C.Order, Idempotent: false);
}
