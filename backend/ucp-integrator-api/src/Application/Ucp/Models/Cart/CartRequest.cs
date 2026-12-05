using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Cart;

/// <summary>The body of Create and Update Cart; Update replaces the cart's agent-writable fields.</summary>
public sealed record CartRequest
{
    public IReadOnlyList<UcpLineItemRequest>? LineItems { get; init; }

    public UcpBuyer? Buyer { get; init; }

    public UcpContext? Context { get; init; }

    public UcpDiscounts? Discounts { get; init; }
}
