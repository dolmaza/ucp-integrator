using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record CatalogSearchRequest
{
    public string? Query { get; init; }

    public UcpContext? Context { get; init; }

    public CatalogSearchFilters? Filters { get; init; }

    public PaginationRequest? Pagination { get; init; }
}
