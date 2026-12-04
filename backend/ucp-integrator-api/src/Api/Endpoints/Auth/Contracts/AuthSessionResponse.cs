using UcpIntegrator.Application.Auth.Dtos;

namespace UcpIntegrator.Api.Endpoints.Auth.Contracts;

/// <summary>The refresh token is deliberately absent: it travels only in an HttpOnly cookie.</summary>
public sealed record AuthSessionResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, AdminProfileDto Profile)
{
    public static AuthSessionResponse From(AuthSessionDto session) =>
        new(session.AccessToken.Value, session.AccessToken.ExpiresAt, session.Profile);
}
