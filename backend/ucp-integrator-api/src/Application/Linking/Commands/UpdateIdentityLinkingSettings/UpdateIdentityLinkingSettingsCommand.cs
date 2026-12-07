using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Linking.Dtos;

namespace UcpIntegrator.Application.Linking.Commands.UpdateIdentityLinkingSettings;

/// <param name="Revision">The revision the edit was based on; 0 to save for the first time.</param>
public sealed record UpdateIdentityLinkingSettingsCommand(
    int Revision, bool Enabled, string? SmsSender, OtpPolicyDto Otp, TokenPolicyDto Tokens, bool NotifySavedCardCharges, string? EmailSender = null,
    int? MaxSmsPerHour = null, IReadOnlyList<string>? AllowedCountryCodes = null) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of(
            "identity_linking.update", null, ("enabled", Enabled), ("notifySavedCardCharges", NotifySavedCardCharges), ("maxSmsPerHour", MaxSmsPerHour),
            ("allowedCountryCodes", AllowedCountryCodes), ("otp", Otp), ("tokens", Tokens));
}
