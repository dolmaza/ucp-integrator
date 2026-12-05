using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Commerce;

/// <summary>Optional: without it, the integrator's own fallback shipping rules apply (PLAN §3.6).</summary>
public interface IFulfillmentPort
{
    Task<Result<FulfillmentOptions>> GetOptionsAsync(CartRefInput input, CancellationToken cancellationToken);
}
