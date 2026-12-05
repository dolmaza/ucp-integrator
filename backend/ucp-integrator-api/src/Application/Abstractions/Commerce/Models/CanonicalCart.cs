namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

/// <summary>The platform's server-side cart as last read (ADR-0003); never cached.</summary>
public sealed record CanonicalCart(
    string Ref,
    string Currency,
    IReadOnlyList<CartLine> Lines,
    Money Subtotal,
    Money Total,
    Money? DiscountTotal = null,
    Money? ShippingTotal = null,
    Money? TaxTotal = null,
    IReadOnlyList<AppliedDiscount>? Discounts = null,
    BuyerIdentity? Buyer = null,
    CanonicalAddress? ShippingAddress = null,
    string? SelectedFulfillmentOptionId = null);
