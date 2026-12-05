using UcpIntegrator.Application.Store.Dtos;

namespace UcpIntegrator.Application.Store.Commands.UpdateStoreSettings;

/// <param name="Revision">The revision the edit was based on; 0 to save for the first time.</param>
public sealed record UpdateStoreSettingsCommand(
    int Revision,
    string Name,
    string Currency,
    string? StorefrontUrl,
    string? TermsUrl,
    string? PrivacyUrl,
    BuyerFieldsDto BuyerFields);
