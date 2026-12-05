using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.BuildingBlocks.Results;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Catalog.Queries.SearchCatalog;

internal sealed class SearchCatalogQueryHandler(CatalogReader reader) : IQueryHandler<SearchCatalogQuery, UcpOutcome<CatalogSearchResponse>>
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 50;

    public async Task<Result<UcpOutcome<CatalogSearchResponse>>> HandleAsync(SearchCatalogQuery query, CancellationToken cancellationToken)
    {
        var (ucp, request) = (query.Ucp, query.Request);
        if (request.Query is { Length: > 500 })
        {
            return UcpErrors.InvalidRequest("`query` is at most 500 characters.");
        }

        if (request.Pagination?.Limit is < 1)
        {
            return UcpErrors.InvalidRequest("`pagination.limit` must be at least 1.");
        }

        var input = new CatalogSearchInput(
            Query: string.IsNullOrWhiteSpace(request.Query) ? null : request.Query.Trim(),
            Category: request.Filters?.Categories?.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c)),
            Locale: request.Context?.Language,
            Cursor: request.Pagination?.Cursor,
            PageSize: Math.Min(request.Pagination?.Limit ?? DefaultLimit, MaxLimit));

        var page = await reader.SearchAsync(ucp.Ports, input, cancellationToken);
        if (page.IsFailure)
        {
            return page.Error;
        }

        return UcpOutcomes.Accept(new CatalogSearchResponse(
            ucp.Metadata(C.CatalogSearch),
            [.. page.Value.Items.Select(p => ProductMapping.ToView(p))],
            new PaginationResponse(page.Value.NextCursor is not null, page.Value.NextCursor)));
    }
}
