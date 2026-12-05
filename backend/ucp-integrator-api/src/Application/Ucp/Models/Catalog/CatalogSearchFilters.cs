namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record CatalogSearchFilters(IReadOnlyList<string>? Categories = null);
