namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

public sealed record CatalogLookupInput(IReadOnlyList<string> Ids, string? Locale = null);
