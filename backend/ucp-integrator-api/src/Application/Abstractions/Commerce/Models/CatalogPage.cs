namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

/// <param name="NextCursor">Opaque position of the next page; absent on the last page.</param>
public sealed record CatalogPage(IReadOnlyList<CanonicalProduct> Items, string? NextCursor = null);
