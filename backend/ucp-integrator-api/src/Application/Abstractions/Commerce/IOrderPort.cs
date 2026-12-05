using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Commerce;

public interface IOrderPort
{
    /// <summary>Turns the cart into an unpaid order; the platform holds the stock from here (ADR-0005).</summary>
    Task<Result<CanonicalOrder>> PlacePendingAsync(PlacePendingOrderInput input, CancellationToken cancellationToken);

    Task<Result<CanonicalOrder>> GetAsync(OrderRefInput input, CancellationToken cancellationToken);

    Task<Result<OrderPage>> ListForCustomerAsync(ListCustomerOrdersInput input, CancellationToken cancellationToken);

    Task<Result<CanonicalOrder>> CancelAsync(OrderRefInput input, CancellationToken cancellationToken);
}
