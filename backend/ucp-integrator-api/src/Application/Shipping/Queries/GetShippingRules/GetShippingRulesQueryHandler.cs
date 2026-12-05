using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Settings;
using UcpIntegrator.Application.Shipping.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Application.Shipping.Queries.GetShippingRules;

internal sealed class GetShippingRulesQueryHandler(ISettingsReadService settings, IActiveConnector connector)
    : IQueryHandler<GetShippingRulesQuery, ShippingRulesDto>
{
    public async Task<Result<ShippingRulesDto>> HandleAsync(GetShippingRulesQuery query, CancellationToken cancellationToken)
    {
        var rules = await settings.GetShippingRulesAsync(cancellationToken);
        if (rules is null)
        {
            var store = await settings.GetStoreSettingsAsync(cancellationToken);
            rules = new ShippingRulesDto(0, store?.Currency ?? Store.Dtos.StoreSettingsDto.Defaults.Currency, []);
        }

        var ports = await connector.GetAsync(cancellationToken);
        return rules with { ConnectorQuotesFulfillment = ports?.Manifest.Supports(OperationKeys.FulfillmentGetOptions) == true };
    }
}
