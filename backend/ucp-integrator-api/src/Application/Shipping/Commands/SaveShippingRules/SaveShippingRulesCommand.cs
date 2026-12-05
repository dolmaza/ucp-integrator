using UcpIntegrator.Application.Shipping.Dtos;

namespace UcpIntegrator.Application.Shipping.Commands.SaveShippingRules;

/// <param name="Revision">The revision the edit was based on; 0 to save for the first time.</param>
public sealed record SaveShippingRulesCommand(int Revision, string Currency, IReadOnlyList<ShippingRateDto> Rates);
