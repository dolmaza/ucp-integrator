using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Models.Catalog;

namespace UcpIntegrator.Application.Catalog;

/// <summary>
/// The search filters the gateway enforces itself, because the canonical search takes at most one category and no
/// price. One category is still pushed down to the connector; with several, the connector is asked for none and the
/// page is narrowed here. A page may come back short, which pagination allows (limit is a requested size).
/// </summary>
internal sealed record SearchFilter(IReadOnlySet<string> Categories, long? MinPrice, long? MaxPrice)
{
    public static SearchFilter From(CatalogSearchFilters? filters, bool applyPrice) => new(
        (filters?.Categories ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase),
        applyPrice ? filters?.Price?.Min : null,
        applyPrice ? filters?.Price?.Max : null);

    /// <summary>The category the connector can filter on itself: only when exactly one was asked for.</summary>
    public string? PushedDownCategory => Categories.Count == 1 ? Categories.First() : null;

    public bool Matches(CanonicalProduct product) =>
        (Categories.Count <= 1 || (product.Category is { } category && Categories.Contains(category)))
        && ((MinPrice is null && MaxPrice is null) || Prices(product).Any(InRange));

    private bool InRange(long amount) => (MinPrice is not { } min || amount >= min) && (MaxPrice is not { } max || amount <= max);

    /// <summary>A product is in range when its own price or any variant's price is.</summary>
    private static IEnumerable<long> Prices(CanonicalProduct product) =>
        [product.Price.AmountMinor, .. (product.Variants ?? []).Where(v => v.Price is not null).Select(v => v.Price!.AmountMinor)];
}
