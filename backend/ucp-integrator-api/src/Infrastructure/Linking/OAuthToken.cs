using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Infrastructure.Linking;

/// <summary>An access or refresh token of a linked identity. Only its SHA-256 is kept; the raw value is the platform's alone.</summary>
internal sealed class OAuthToken
{
    public const string Access = "access";
    public const string Refresh = "refresh";

    public Guid Id { get; init; }

    public IdentityLinkId LinkId { get; init; }

    public OAuthClientId ClientId { get; init; }

    public required string Kind { get; init; }

    public required string TokenHash { get; init; }

    public string[] Scopes { get; init; } = [];

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }

    /// <summary>When a refresh token was exchanged; a second exchange is a replay.</summary>
    public DateTimeOffset? ConsumedAt { get; init; }

    public DateTimeOffset? RevokedAt { get; init; }

    /// <summary>
    /// On a consumed refresh token, for the retry grace period: the tokens it was exchanged for, sealed with the vault
    /// key, so a retry of a lost response is answered with them (ADR-0015).
    /// </summary>
    public string? SealedSuccessor { get; init; }
}
