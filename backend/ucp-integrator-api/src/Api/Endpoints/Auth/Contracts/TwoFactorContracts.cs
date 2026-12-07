namespace UcpIntegrator.Api.Endpoints.Auth.Contracts;

public sealed record TwoFactorCodeRequest(string Code);

public sealed record TwoFactorDisableRequest(string Password);

/// <param name="RecoveryCodes">Shown once: each signs the admin in one time without the authenticator.</param>
public sealed record TwoFactorEnabledResponse(IReadOnlyList<string> RecoveryCodes, AuthSessionResponse Session);
