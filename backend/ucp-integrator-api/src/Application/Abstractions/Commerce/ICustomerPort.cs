using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Commerce;

/// <summary>Optional: needed for identity linking and the saved-card path.</summary>
public interface ICustomerPort
{
    /// <returns>The customer, or <c>null</c> when the platform has none with that phone.</returns>
    Task<Result<CanonicalCustomer?>> FindByPhoneAsync(FindCustomerByPhoneInput input, CancellationToken cancellationToken);

    Task<Result<CustomerAddresses>> GetAddressesAsync(CustomerRefInput input, CancellationToken cancellationToken);

    Task<Result<SavedPaymentTokens>> ListSavedPaymentTokensAsync(CustomerRefInput input, CancellationToken cancellationToken);
}
