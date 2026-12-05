namespace UcpIntegrator.Application.Shipping.Dtos;

/// <param name="Revision">0 while no rules have been saved.</param>
/// <param name="ConnectorQuotesFulfillment">
/// The live connector quotes shipping itself, so these rules are not used while it stays published.
/// </param>
public sealed record ShippingRulesDto(int Revision, string Currency, IReadOnlyList<ShippingRateDto> Rates, bool ConnectorQuotesFulfillment = false);
