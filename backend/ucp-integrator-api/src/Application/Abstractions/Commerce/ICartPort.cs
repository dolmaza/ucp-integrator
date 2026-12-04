using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Commerce;

/// <summary>The platform's server-side cart (ADR-0003): every call returns the cart as the platform now holds it.</summary>
public interface ICartPort
{
    Task<Result<CanonicalCart>> CreateAsync(CreateCartInput input, CancellationToken cancellationToken);

    Task<Result<CanonicalCart>> GetAsync(CartRefInput input, CancellationToken cancellationToken);

    Task<Result<CanonicalCart>> SetLinesAsync(SetCartLinesInput input, CancellationToken cancellationToken);

    Task<Result<CanonicalCart>> SetBuyerAsync(SetCartBuyerInput input, CancellationToken cancellationToken);

    Task<Result<CanonicalCart>> SetShippingAddressAsync(SetShippingAddressInput input, CancellationToken cancellationToken);

    Task<Result<CanonicalCart>> SelectFulfillmentOptionAsync(SelectFulfillmentOptionInput input, CancellationToken cancellationToken);

    Task<Result<CanonicalCart>> ApplyDiscountCodesAsync(ApplyDiscountCodesInput input, CancellationToken cancellationToken);
}
