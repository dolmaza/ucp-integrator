using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Application.Store.Dtos;

/// <param name="Revision">0 while nothing has been saved and the defaults apply.</param>
public sealed record StoreSettingsDto(
    int Revision,
    string Name,
    string Currency,
    string? StorefrontUrl,
    string? TermsUrl,
    string? PrivacyUrl,
    BuyerFieldsDto BuyerFields)
{
    public static readonly StoreSettingsDto Defaults = From(StoreSettings.Defaults()) with { Revision = 0 };

    public static StoreSettingsDto From(StoreSettings settings) => new(
        settings.Revision,
        settings.Profile.Name,
        settings.Profile.Currency,
        settings.Profile.StorefrontUrl,
        settings.Profile.TermsUrl,
        settings.Profile.PrivacyUrl,
        BuyerFieldsDto.From(settings.BuyerFields));
}
