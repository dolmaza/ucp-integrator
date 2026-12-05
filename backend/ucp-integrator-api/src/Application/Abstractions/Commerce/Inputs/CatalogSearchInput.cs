namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

public sealed record CatalogSearchInput(
    string? Query = null,
    string? Category = null,
    string? Locale = null,
    string? Cursor = null,
    int PageSize = 20);
