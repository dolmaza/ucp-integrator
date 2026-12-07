namespace UcpIntegrator.Api.Endpoints.Auth.Contracts;

/// <param name="Code">For an account with two-step sign-in: the authenticator's code, or a recovery code.</param>
public sealed record LoginRequest(string Email, string Password, string? Code = null);
