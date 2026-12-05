using UcpIntegrator.Application.Shipping.Dtos;
using UcpIntegrator.Application.Store.Dtos;

namespace UcpIntegrator.Application.Abstractions.Settings;

public interface ISettingsReadService
{
    Task<StoreSettingsDto?> GetStoreSettingsAsync(CancellationToken cancellationToken);

    Task<ShippingRulesDto?> GetShippingRulesAsync(CancellationToken cancellationToken);
}
