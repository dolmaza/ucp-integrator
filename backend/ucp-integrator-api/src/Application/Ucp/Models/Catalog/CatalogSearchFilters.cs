namespace UcpIntegrator.Application.Ucp.Models.Catalog;

/// <param name="Categories">Matches products in any of them (OR).</param>
/// <param name="Price">Bounds in minor units of <c>context.currency</c>.</param>
public sealed record CatalogSearchFilters(IReadOnlyList<string>? Categories = null, PriceFilter? Price = null);

public sealed record PriceFilter(long? Min = null, long? Max = null);
