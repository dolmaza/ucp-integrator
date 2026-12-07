using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking;

/// <summary>Renders the identity linking settings with whether linking is live and what blocks it.</summary>
internal sealed class IdentityLinkingSettingsView(IdentityLinkingReadiness readiness, IOptions<UcpOptions> options)
{
    public async Task<IdentityLinkingSettingsDto> RenderAsync(IdentityLinkingSettings settings, bool saved, CancellationToken cancellationToken)
    {
        var status = await readiness.ForAsync(settings, cancellationToken);
        var issuer = string.IsNullOrWhiteSpace(options.Value.PublicBaseUrl) ? null : options.Value.PublicBaseUrl.TrimEnd('/');
        return new IdentityLinkingSettingsDto(
            settings.Enabled,
            settings.SmsSender,
            settings.EmailSender,
            settings.MaxSmsPerHour,
            settings.AllowedCountryCodes,
            new OtpPolicyDto(settings.CodeLength, settings.CodeLifetimeSeconds, settings.MaxCodeAttempts, settings.ResendCooldownSeconds, settings.MaxCodesPerPhonePerHour),
            new TokenPolicyDto(settings.AccessTokenLifetimeMinutes, settings.RefreshTokenLifetimeDays),
            settings.NotifySavedCardCharges,
            new IdentityLinkingStatusDto(status.Active, status.SmsReady, status.ConnectorReady, status.SavedAddresses, status.SavedCards, issuer, status.EmailReady),
            LinkingScopes.Supported,
            saved ? settings.Revision : 0,
            saved ? settings.UpdatedAt : null);
    }
}
