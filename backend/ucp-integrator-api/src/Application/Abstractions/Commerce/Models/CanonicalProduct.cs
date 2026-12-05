namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record CanonicalProduct(
    string Id,
    string Title,
    Money Price,
    bool Available,
    string? Description = null,
    string? Url = null,
    IReadOnlyList<string>? ImageUrls = null,
    Money? CompareAtPrice = null,
    int? StockQuantity = null,
    string? Category = null,
    string? Sku = null,
    IReadOnlyList<CanonicalVariant>? Variants = null);
