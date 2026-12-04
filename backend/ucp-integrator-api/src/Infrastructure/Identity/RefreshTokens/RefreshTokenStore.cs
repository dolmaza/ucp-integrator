using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Infrastructure.Identity.Tokens;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Identity.RefreshTokens;

internal sealed class RefreshTokenStore(UcpIntegratorDbContext db, IOptions<JwtOptions> options, TimeProvider clock)
    : IRefreshTokenStore
{
    public async Task<IssuedToken?> IssueAsync(Guid userId, Guid familyId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockUserAsync(userId, cancellationToken);

        // Under the lock a revocation has either fully happened (refuse) or will run after this commit
        // and include the new token. Either way no successor of a revoked family stays redeemable.
        if (await db.RefreshTokens.AnyAsync(t => t.FamilyId == familyId && t.RevokedAt != null, cancellationToken))
        {
            return null;
        }

        var raw = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var now = clock.GetUtcNow();
        var token = new RefreshToken
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            FamilyId = familyId,
            TokenHash = Hash(raw),
            CreatedAt = now,
            ExpiresAt = now + options.Value.RefreshTokenLifetime,
        };

        db.RefreshTokens.Add(token);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new IssuedToken(raw, token.ExpiresAt);
    }

    public async Task<RefreshTokenRedemption> RedeemAsync(string rawToken, CancellationToken cancellationToken)
    {
        var hash = Hash(rawToken);
        var token = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        var now = clock.GetUtcNow();

        if (token is null || token.RevokedAt is not null)
        {
            return new RefreshTokenRedemption.Rejected();
        }

        if (token.ConsumedAt is not null)
        {
            return new RefreshTokenRedemption.Reused(token.UserId, token.FamilyId);
        }

        if (token.ExpiresAt <= now)
        {
            return new RefreshTokenRedemption.Rejected();
        }

        // The conditional update is the atomic claim: of two concurrent redemptions only one sees a row change.
        var claimed = await db.RefreshTokens
            .Where(t => t.Id == token.Id && t.ConsumedAt == null && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ConsumedAt, now), cancellationToken);

        return claimed == 1
            ? new RefreshTokenRedemption.Redeemed(token.UserId, token.FamilyId)
            : new RefreshTokenRedemption.Reused(token.UserId, token.FamilyId);
    }

    public async Task RevokeFamilyAsync(Guid familyId, CancellationToken cancellationToken)
    {
        var userId = await db.RefreshTokens
            .Where(t => t.FamilyId == familyId)
            .Select(t => (Guid?)t.UserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (userId is { } id)
        {
            await RevokeLockedAsync(id, db.RefreshTokens.Where(t => t.FamilyId == familyId), cancellationToken);
        }
    }

    public async Task RevokeFamilyOfAsync(string rawToken, CancellationToken cancellationToken)
    {
        var hash = Hash(rawToken);
        var familyId = await db.RefreshTokens
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId)
            .SingleOrDefaultAsync(cancellationToken);

        if (familyId is { } id)
        {
            await RevokeFamilyAsync(id, cancellationToken);
        }
    }

    public async Task RevokeAllForUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await RevokeLockedAsync(userId, db.RefreshTokens.Where(t => t.UserId == userId), cancellationToken);

    private async Task<int> RevokeLockedAsync(Guid userId, IQueryable<RefreshToken> tokens, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockUserAsync(userId, cancellationToken);

        var now = clock.GetUtcNow();
        var revoked = await tokens
            .Where(t => t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return revoked;
    }

    /// <summary>
    /// Transaction-scoped Postgres advisory lock per user: issuing and revoking a user's tokens never interleave.
    /// Admin accounts are few, so per-user contention is negligible.
    /// </summary>
    private async Task LockUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var bytes = userId.ToByteArray();
        var key = BitConverter.ToInt64(bytes, 0) ^ BitConverter.ToInt64(bytes, 8);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
    }

    private static byte[] Hash(string rawToken) => SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
}
