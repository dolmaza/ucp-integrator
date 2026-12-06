using UcpIntegrator.Application.Linking.Dtos;

namespace UcpIntegrator.Api.Endpoints.Identity.Contracts;

public sealed record UpdateIdentityLinkingSettingsRequest(
    int Revision, bool Enabled, string? SmsSender, OtpPolicyDto Otp, TokenPolicyDto Tokens, bool NotifySavedCardCharges, string? EmailSender = null,
    int? MaxSmsPerHour = null, IReadOnlyList<string>? AllowedCountryCodes = null);

public sealed record SendTestSmsRequest(string Phone, string? Locale);

public sealed record RegisterOAuthClientRequest(Guid AgentId, string Name, IReadOnlyList<string> RedirectUris, bool Confidential);

public sealed record UpdateOAuthClientRequest(int Revision, string Name, IReadOnlyList<string> RedirectUris, bool Disabled);
