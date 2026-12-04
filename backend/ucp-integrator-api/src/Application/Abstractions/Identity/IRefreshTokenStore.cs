namespace UcpIntegrator.Application.Abstractions.Identity;

/// <summary>Opaque refresh tokens, persisted only as hashes and grouped into rotation families.</summary>
public interface IRefreshTokenStore
{
    Task<IssuedToken> IssueAsync(Guid userId, Guid familyId, CancellationToken cancellationToken);

    /// <summary>Atomically consumes the token; a second redemption of the same token reports <see cref="RefreshTokenRedemption.Reused"/>.</summary>
    Task<RefreshTokenRedemption> RedeemAsync(string rawToken, CancellationToken cancellationToken);

    Task RevokeFamilyAsync(Guid familyId, CancellationToken cancellationToken);

    Task RevokeFamilyOfAsync(string rawToken, CancellationToken cancellationToken);

    Task RevokeAllForUserAsync(Guid userId, CancellationToken cancellationToken);
}
