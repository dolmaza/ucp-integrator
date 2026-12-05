using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.BuildingBlocks.Results;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Catalog.Queries.GetProduct;

/// <summary>One product with all its variants; an unknown id is a business outcome, not a 404 (catalog/lookup.md).</summary>
internal sealed class GetProductQueryHandler(CatalogReader reader) : IQueryHandler<GetProductQuery, UcpOutcome<GetProductResponse>>
{
    public async Task<Result<UcpOutcome<GetProductResponse>>> HandleAsync(GetProductQuery query, CancellationToken cancellationToken)
    {
        var (ucp, request) = (query.Ucp, query.Request);
        if (!ItemReference.TryParse(request.Id, out var reference))
        {
            return UcpErrors.InvalidRequest("`id` is required.");
        }

        var found = await reader.LookupAsync(ucp.Ports, [reference.ProductId], request.Context?.Language, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        if (found.Value.FirstOrDefault(p => p.Id == reference.ProductId) is not { } product)
        {
            return UcpOutcomes.Refuse<GetProductResponse>(new UcpErrorResponse
            {
                Ucp = ucp.Metadata(C.CatalogLookup) with { Status = "error" },
                Messages = [UcpMessage.Error(UcpErrorCodes.NotFound, $"No product has the identifier {request.Id}.", UcpSeverity.Unrecoverable)],
            });
        }

        return UcpOutcomes.Accept(new GetProductResponse(ucp.Metadata(C.CatalogLookup), ProductMapping.ToView(product)));
    }
}
