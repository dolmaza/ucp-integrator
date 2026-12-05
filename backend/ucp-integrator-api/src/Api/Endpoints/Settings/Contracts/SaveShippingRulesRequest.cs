using UcpIntegrator.Application.Shipping.Dtos;

namespace UcpIntegrator.Api.Endpoints.Settings.Contracts;

public sealed record SaveShippingRulesRequest(int Revision, string Currency, IReadOnlyList<ShippingRateDto> Rates);
