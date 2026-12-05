using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.BuildingBlocks.Results;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Catalog.Queries.SearchCatalog;

internal sealed class SearchCatalogQueryHandler(CatalogReader reader, StoreSettingsProvider store) : IQueryHandler<SearchCatalogQuery, UcpOutcome<CatalogSearchResponse>>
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

        if (request.Filters?.Price is { } price && (price.Min < 0 || price.Max < 0 || price.Min > price.Max))
        {
            return UcpErrors.InvalidRequest("`filters.price` needs non-negative bounds with `min` no greater than `max`.");
        }

        // Bounds are in context.currency. The gateway does not convert, so it applies them only when they are already
        // in the store's currency (or no currency was named) and otherwise says it ignored them (price_filter.json).
        List<UcpMessage> messages = [];
        var applyPrice = true;
        if (request.Filters?.Price is not null && request.Context?.Currency is { } currency)
        {
            var presentment = (await store.CurrentAsync(cancellationToken)).Profile.Currency;
            applyPrice = string.Equals(currency, presentment, StringComparison.OrdinalIgnoreCase);
            if (!applyPrice)
            {
                messages.Add(UcpMessage.Info(
                    "filter_ignored", $"Prices are in {presentment}; the price filter in {currency} was not applied.", "$.filters.price"));
            }
        }

        var filter = SearchFilter.From(request.Filters, applyPrice);
        var input = new CatalogSearchInput(
            Query: string.IsNullOrWhiteSpace(request.Query) ? null : request.Query.Trim(),
            Category: filter.PushedDownCategory,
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
            [.. page.Value.Items.Where(filter.Matches).Select(p => ProductMapping.ToView(p))],
            new PaginationResponse(page.Value.NextCursor is not null, page.Value.NextCursor),
            messages.Count > 0 ? messages : null));
    }
}
