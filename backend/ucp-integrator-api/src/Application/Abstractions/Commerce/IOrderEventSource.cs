using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Commerce;

/// <summary>The polling fallback for order status changes when platform webhooks are unavailable.</summary>
public interface IOrderEventSource
{
    Task<Result<OrderChangesPage>> PollChangedSinceAsync(PollOrderChangesInput input, CancellationToken cancellationToken);
}
