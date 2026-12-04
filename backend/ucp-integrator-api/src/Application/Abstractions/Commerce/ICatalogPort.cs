using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Commerce;

public interface ICatalogPort
{
    Task<Result<CatalogPage>> SearchAsync(CatalogSearchInput input, CancellationToken cancellationToken);

    Task<Result<CatalogLookupResult>> LookupAsync(CatalogLookupInput input, CancellationToken cancellationToken);
}
