using UcpIntegrator.Application.Store.Dtos;

namespace UcpIntegrator.Api.Endpoints.Settings.Contracts;

public sealed record UpdateStoreSettingsRequest(
    int Revision, string Name, string Currency, string? StorefrontUrl, string? TermsUrl, string? PrivacyUrl, BuyerFieldsDto BuyerFields);
