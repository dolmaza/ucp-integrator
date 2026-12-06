using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Abstractions.Linking;

/// <summary>
/// Opaque access and refresh tokens of linked identities, stored only as SHA-256 hashes (ADR-0015). Refresh tokens
/// rotate: each is good once, and a second redemption revokes the whole link.
/// </summary>
public interface IOAuthTokenStore
{
    Task<IssuedTokenPair> IssueAsync(
        IdentityLinkId linkId, OAuthClientId clientId, IReadOnlyList<string> scopes, TimeSpan accessLifetime, TimeSpan refreshLifetime,
        CancellationToken cancellationToken);

    /// <summary>
    /// Consumes a refresh token. A token consumed less than <paramref name="retryGrace"/> ago whose new tokens were
    /// remembered is a retry, not a theft.
    /// </summary>
    Task<RefreshRedemption> RedeemRefreshAsync(string rawToken, OAuthClientId clientId, TimeSpan retryGrace, CancellationToken cancellationToken);

    /// <summary>Keeps, sealed, the tokens the consumed refresh token <paramref name="tokenId"/> was exchanged for, to answer a retry.</summary>
    Task RememberSuccessorAsync(Guid tokenId, string sealedSuccessor, CancellationToken cancellationToken);

    /// <summary>The live grant an access token carries, or null when it is unknown, expired, revoked, or its link or client is.</summary>
    Task<AccessGrant?> ValidateAccessAsync(string rawToken, CancellationToken cancellationToken);

    /// <summary>
    /// RFC 7009. An access token is revoked alone; a refresh token revokes its link and every token of it. A token of
    /// another client is left alone.
    /// </summary>
    Task<IdentityLinkId?> RevokeAsync(string rawToken, OAuthClientId clientId, CancellationToken cancellationToken);

    /// <summary>
    /// Revokes every token of the link within the request's unit of work: it takes effect when the unit of work is
    /// saved, together with the change to the link, or not at all.
    /// </summary>
    Task RevokeLinkTokensAsync(IdentityLinkId linkId, CancellationToken cancellationToken);
}

public sealed record IssuedTokenPair(string AccessToken, DateTimeOffset AccessExpiresAt, string RefreshToken, DateTimeOffset RefreshExpiresAt);

/// <param name="SealedProfile">The linked customer's details, sealed (<see cref="Linking.LinkedProfiles"/>).</param>
public sealed record AccessGrant(IdentityLinkId LinkId, Guid AgentId, string CustomerRef, IReadOnlyList<string> Scopes, string SealedProfile);

public abstract record RefreshRedemption
{
    private RefreshRedemption()
    {
    }

    /// <param name="TokenId">The consumed token, to remember its successor against.</param>
    public sealed record Redeemed(IdentityLinkId LinkId, IReadOnlyList<string> Scopes, Guid TokenId) : RefreshRedemption;

    /// <summary>Sent again within the grace period: the answer to the first exchange, sealed.</summary>
    public sealed record Retried(IdentityLinkId LinkId, string SealedSuccessor) : RefreshRedemption;

    /// <summary>Already used: a stolen copy, or the legitimate one after theft.</summary>
    public sealed record Reused(IdentityLinkId LinkId) : RefreshRedemption;

    public sealed record Rejected : RefreshRedemption;
}
