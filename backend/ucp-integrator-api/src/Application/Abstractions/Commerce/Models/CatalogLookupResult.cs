namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record CatalogLookupResult(IReadOnlyList<CanonicalProduct> Items);
