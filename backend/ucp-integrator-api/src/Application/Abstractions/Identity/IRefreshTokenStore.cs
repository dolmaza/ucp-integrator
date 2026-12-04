namespace UcpIntegrator.Application.Abstractions.Identity;

/// <summary>Opaque refresh tokens, persisted only as hashes and grouped into rotation families.</summary>
public interface IRefreshTokenStore
{
    /// <summary>
    /// Mints the next token of a family, or returns null when the family has been revoked. Issuing and
    /// revoking are serialized per user, so a token minted while a reuse is being handled is never left valid.
    /// </summary>
    Task<IssuedToken?> IssueAsync(Guid userId, Guid familyId, CancellationToken cancellationToken);

    /// <summary>Atomically consumes the token; a second redemption of the same token reports <see cref="RefreshTokenRedemption.Reused"/>.</summary>
    Task<RefreshTokenRedemption> RedeemAsync(string rawToken, CancellationToken cancellationToken);

    Task RevokeFamilyAsync(Guid familyId, CancellationToken cancellationToken);

    Task RevokeFamilyOfAsync(string rawToken, CancellationToken cancellationToken);

    Task RevokeAllForUserAsync(Guid userId, CancellationToken cancellationToken);
}
