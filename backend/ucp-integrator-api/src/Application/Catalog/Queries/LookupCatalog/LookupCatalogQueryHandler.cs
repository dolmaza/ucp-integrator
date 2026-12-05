using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.BuildingBlocks.Results;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Catalog.Queries.LookupCatalog;

internal sealed class LookupCatalogQueryHandler(CatalogReader reader, IOptions<UcpOptions> options)
    : IQueryHandler<LookupCatalogQuery, UcpOutcome<CatalogLookupResponse>>
{
    public async Task<Result<UcpOutcome<CatalogLookupResponse>>> HandleAsync(LookupCatalogQuery query, CancellationToken cancellationToken)
    {
        var (ucp, request) = (query.Ucp, query.Request);
        if (request.Ids is null || request.Ids.Count == 0)
        {
            return UcpErrors.InvalidRequest("`ids` needs at least one identifier.");
        }

        string[] ids = [.. request.Ids.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal)];
        if (ids.Length > options.Value.MaxLookupIds)
        {
            return UcpErrors.RequestTooLarge($"Look up at most {options.Value.MaxLookupIds} identifiers at a time.");
        }

        string[] productIds = [.. ids.Select(id => ItemReference.TryParse(id, out var r) ? r.ProductId : null).OfType<string>().Distinct(StringComparer.Ordinal)];
        var found = await reader.LookupAsync(ucp.Ports, productIds, request.Context?.Language, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var products = LookupResolver.Resolve(ids, found.Value);
        UcpMessage[] missing =
        [
            .. LookupResolver.Unresolved(ids, products)
                .Select(id => UcpMessage.Info(UcpErrorCodes.NotFound, $"No product or variant has the identifier {id}.")),
        ];
        return UcpOutcomes.Accept(new CatalogLookupResponse(ucp.Metadata(C.CatalogLookup), products, missing.Length > 0 ? missing : null));
    }
}
