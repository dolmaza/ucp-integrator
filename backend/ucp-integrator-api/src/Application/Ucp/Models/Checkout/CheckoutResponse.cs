using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Checkout;

public sealed record CheckoutResponse
{
    public required UcpResponseMetadata Ucp { get; init; }

    public required string Id { get; init; }

    public required string Status { get; init; }

    public required string Currency { get; init; }

    public required IReadOnlyList<UcpLineItem> LineItems { get; init; }

    public UcpBuyer? Buyer { get; init; }

    public required IReadOnlyList<UcpTotal> Totals { get; init; }

    public IReadOnlyList<UcpMessage>? Messages { get; init; }

    public required IReadOnlyList<UcpLink> Links { get; init; }

    public string? ExpiresAt { get; init; }

    public string? ContinueUrl { get; init; }

    public FulfillmentState? Fulfillment { get; init; }

    public UcpDiscounts? Discounts { get; init; }

    /// <summary>The order Complete Checkout placed, once the checkout is completed.</summary>
    public UcpOrderConfirmation? Order { get; init; }

    /// <summary>AP2 data (payment_ap2_mandate.json), when negotiated: the business's <c>merchant_authorization</c>.</summary>
    public JsonObject? Ap2 { get; init; }
}

/// <summary>shopping/types/order_confirmation.json.</summary>
public sealed record UcpOrderConfirmation(string Id, string PermalinkUrl, string? Label = null);
