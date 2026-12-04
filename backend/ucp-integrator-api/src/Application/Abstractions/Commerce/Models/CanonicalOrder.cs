namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record CanonicalOrder(
    string Ref,
    OrderStatus Status,
    Money Total,
    string? Number = null,
    string? CustomerRef = null,
    DateTimeOffset? CreatedAt = null);
