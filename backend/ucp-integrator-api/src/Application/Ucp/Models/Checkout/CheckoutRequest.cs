using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Checkout;

/// <summary>The body of Create and Update Checkout; Update is a full replacement of the agent-writable fields.</summary>
public sealed record CheckoutRequest
{
    public IReadOnlyList<UcpLineItemRequest>? LineItems { get; init; }

    public UcpBuyer? Buyer { get; init; }

    public UcpContext? Context { get; init; }

    public FulfillmentRequest? Fulfillment { get; init; }

    public UcpDiscounts? Discounts { get; init; }

    /// <summary>Converts a cart (cart capability); only read on create.</summary>
    public string? CartId { get; init; }
}
