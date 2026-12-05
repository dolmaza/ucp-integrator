namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

/// <param name="Url">The buyer's page for the order on the store's site, if the platform has one.</param>
public sealed record CanonicalOrder(
    string Ref,
    OrderStatus Status,
    Money Total,
    string? Number = null,
    string? CustomerRef = null,
    DateTimeOffset? CreatedAt = null,
    string? Url = null);
