using System.Text.Json.Serialization;

namespace UcpIntegrator.Application.Linking;

/// <summary>The form fields of a token request.</summary>
public sealed record TokenRequest(string? GrantType, string? Code, string? RedirectUri, string? CodeVerifier, string? RefreshToken, string? Scope);

/// <summary>How the client authenticated: HTTP Basic or form fields, never both (RFC 6749 §2.3.1).</summary>
/// <param name="Conflicting">The client used more than one method, or sent different ids.</param>
public sealed record ClientCredentials(string? ClientId, string? Secret, bool Conflicting = false);

public abstract record TokenOutcome
{
    public static implicit operator TokenOutcome(OAuthError error) => new Failed(error);

    public static implicit operator TokenOutcome(TokenResponse response) => new Issued(response);

    public sealed record Issued(TokenResponse Response) : TokenOutcome;

    public sealed record Failed(OAuthError Error) : TokenOutcome;
}

public sealed record TokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("scope")] string Scope);

/// <summary>An RFC 6749 §5.2 error. <see cref="Status"/> is 401 for client authentication failures, else 400.</summary>
public sealed record OAuthError(
    [property: JsonPropertyName("error")] string Error,
    [property: JsonPropertyName("error_description")] string? Description,
    [property: JsonIgnore] int Status = 400)
{
    public static readonly OAuthError InvalidClient = new("invalid_client", "Client authentication failed.", 401);
    public static readonly OAuthError UnauthorizedClient = new("unauthorized_client", "The store does not accept this agent.");
    public static readonly OAuthError UnsupportedGrantType = new("unsupported_grant_type", "Use authorization_code or refresh_token.");
    public static readonly OAuthError InvalidScope = new("invalid_scope", "The scope is unknown or wider than the original grant.");
    public static readonly OAuthError TemporarilyUnavailable = new("temporarily_unavailable", "This store does not offer account linking right now.", 503);

    public static OAuthError InvalidRequest(string description) => new("invalid_request", description);

    public static OAuthError InvalidGrant(string description) => new("invalid_grant", description);
}
