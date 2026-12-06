using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking.Dtos;

public sealed record OtpPolicyDto(int CodeLength, int CodeLifetimeSeconds, int MaxCodeAttempts, int ResendCooldownSeconds, int MaxCodesPerPhonePerHour);

public sealed record TokenPolicyDto(int AccessTokenLifetimeMinutes, int RefreshTokenLifetimeDays);

/// <param name="Active">Agents are offered linking now: switched on, SMS ready, and the connector finds customers by phone.</param>
/// <param name="SmsReady">The Brevo API key is in the vault.</param>
/// <param name="ConnectorReady">The published connector maps <c>customer.findByPhone</c>.</param>
/// <param name="SavedAddresses">It maps <c>customer.getAddresses</c>: linked buyers are offered their saved addresses.</param>
/// <param name="SavedCards">It maps <c>customer.listSavedPaymentTokens</c>: linked buyers can pay with a saved card, where payments allow it.</param>
/// <param name="Issuer">The authorization server's issuer, when the public base URL is configured.</param>
/// <param name="EmailReady">The email provider has its credential (the same Brevo API key).</param>
public sealed record IdentityLinkingStatusDto(
    bool Active, bool SmsReady, bool ConnectorReady, bool SavedAddresses, bool SavedCards, string? Issuer, bool EmailReady);

/// <param name="Revision">0 until first saved.</param>
public sealed record IdentityLinkingSettingsDto(
    bool Enabled,
    string? SmsSender,
    string? EmailSender,
    int MaxSmsPerHour,
    IReadOnlyList<string> AllowedCountryCodes,
    OtpPolicyDto Otp,
    TokenPolicyDto Tokens,
    bool NotifySavedCardCharges,
    IdentityLinkingStatusDto Status,
    IReadOnlyList<string> Scopes,
    int Revision,
    DateTimeOffset? UpdatedAt);

public sealed record OAuthClientDto(
    Guid Id, string Name, Guid AgentId, string AgentName, string AgentProfileUrl, IReadOnlyList<string> RedirectUris, bool Confidential,
    DateTimeOffset CreatedAt, DateTimeOffset? DisabledAt, int Revision, int ActiveLinks)
{
    public static OAuthClientDto From(OAuthClientRow row) => new(
        row.Id, row.Name, row.AgentId, row.AgentName, row.AgentProfileUrl, row.RedirectUris, row.Confidential, row.CreatedAt, row.DisabledAt, row.Revision,
        row.ActiveLinks);
}

/// <param name="Secret">The client secret, shown once; null for a public client.</param>
public sealed record OAuthClientCredentialsDto(OAuthClientDto Client, string? Secret);

public sealed record IdentityLinkDto(
    Guid Id, Guid ClientId, string ClientName, string AgentName, string CustomerRef, string MaskedPhone, IReadOnlyList<string> Scopes,
    DateTimeOffset LinkedAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt, string? RevokedReason)
{
    public static IdentityLinkDto From(IdentityLinkRow row) => new(
        row.Id, row.ClientId, row.ClientName, row.AgentName, row.CustomerRef, row.MaskedPhone, row.Scopes, row.LinkedAt, row.LastUsedAt, row.RevokedAt,
        row.RevokedReason);
}
