using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Linking;

/// <summary>
/// Issues tokens into the request's unit of work (so they commit with the link they belong to) and revokes a link's
/// tokens in it too. A refresh token is consumed by a single statement in that unit of work as well, so two
/// redemptions of one refresh token can never both succeed, and a redemption that is not saved consumed nothing.
/// </summary>
internal sealed class OAuthTokenStore(UcpIntegratorDbContext db, NpgsqlDataSource dataSource, TimeProvider clock) : IOAuthTokenStore
{
    private static readonly TimeSpan LastUsedGranularity = TimeSpan.FromMinutes(1);

    public Task<IssuedTokenPair> IssueAsync(
        IdentityLinkId linkId, OAuthClientId clientId, IReadOnlyList<string> scopes, TimeSpan accessLifetime, TimeSpan refreshLifetime,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var access = LinkingCrypto.NewSecret(LinkingCrypto.AccessTokenPrefix);
        var refresh = LinkingCrypto.NewSecret(LinkingCrypto.RefreshTokenPrefix);
        db.OAuthTokens.Add(Row(OAuthToken.Access, access, now + accessLifetime));
        db.OAuthTokens.Add(Row(OAuthToken.Refresh, refresh, now + refreshLifetime));
        return Task.FromResult(new IssuedTokenPair(access, now + accessLifetime, refresh, now + refreshLifetime));

        OAuthToken Row(string kind, string raw, DateTimeOffset expiresAt) => new()
        {
            Id = Guid.CreateVersion7(),
            LinkId = linkId,
            ClientId = clientId,
            Kind = kind,
            TokenHash = LinkingCrypto.Sha256Hex(raw),
            Scopes = [.. scopes],
            CreatedAt = now,
            ExpiresAt = expiresAt,
        };
    }

    public async Task<RefreshRedemption> RedeemRefreshAsync(string rawToken, OAuthClientId clientId, TimeSpan retryGrace, CancellationToken cancellationToken)
    {
        if (!rawToken.StartsWith(LinkingCrypto.RefreshTokenPrefix, StringComparison.Ordinal))
        {
            return new RefreshRedemption.Rejected();
        }

        var hash = LinkingCrypto.Sha256Hex(rawToken);
        var now = clock.GetUtcNow();

        // In the unit of work's transaction: the token is consumed only if what it is exchanged for is saved too
        // (UnitOfWork.SaveChangesAsync commits both). A second redemption waits on the row for that outcome.
        var (connection, transaction) = await InTransactionAsync(cancellationToken);
        var consumed = await connection.QuerySingleOrDefaultAsync<TokenRow>(new CommandDefinition(
            """
            update oauth_tokens set consumed_at = @now
            where token_hash = @hash and kind = 'refresh' and client_id = @client
              and consumed_at is null and revoked_at is null and expires_at > @now
            returning id, link_id, scopes
            """,
            new { hash, client = clientId.Value, now },
            transaction,
            cancellationToken: cancellationToken));
        if (consumed is not null)
        {
            // Answers remembered for retries are of no use once their grace period is over.
            await connection.ExecuteAsync(new CommandDefinition(
                "update oauth_tokens set sealed_successor = null where link_id = @link and sealed_successor is not null and consumed_at <= @cutoff",
                new { link = consumed.LinkId, cutoff = now - retryGrace },
                transaction,
                cancellationToken: cancellationToken));
            return new RefreshRedemption.Redeemed(new IdentityLinkId(consumed.LinkId), consumed.Scopes, consumed.Id);
        }

        var used = await connection.QuerySingleOrDefaultAsync<UsedRow>(new CommandDefinition(
            """
            select link_id, consumed_at, revoked_at, sealed_successor from oauth_tokens
            where token_hash = @hash and kind = 'refresh' and client_id = @client and consumed_at is not null
            """,
            new { hash, client = clientId.Value },
            transaction,
            cancellationToken: cancellationToken));
        if (used is null)
        {
            return new RefreshRedemption.Rejected();
        }

        if (used.RevokedAt is null && now - used.ConsumedAt < retryGrace)
        {
            // Sent again moments after it was exchanged: the platform did not get the answer. It gets the same one.
            // While the first exchange is still being answered there is nothing to give yet; that is not theft either.
            return used.SealedSuccessor is { } successor
                ? new RefreshRedemption.Retried(new IdentityLinkId(used.LinkId), successor)
                : new RefreshRedemption.Rejected();
        }

        // Exchanged a while ago: whoever holds it now may not be the platform.
        return new RefreshRedemption.Reused(new IdentityLinkId(used.LinkId));
    }

    public async Task RememberSuccessorAsync(Guid tokenId, string sealedSuccessor, CancellationToken cancellationToken)
    {
        var (connection, transaction) = await InTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "update oauth_tokens set sealed_successor = @sealedSuccessor where id = @tokenId and consumed_at is not null",
            new { tokenId, sealedSuccessor },
            transaction,
            cancellationToken: cancellationToken));
    }

    /// <summary>The unit of work's connection and transaction, opening the transaction when there is none yet.</summary>
    private async Task<(System.Data.Common.DbConnection Connection, System.Data.Common.DbTransaction Transaction)> InTransactionAsync(
        CancellationToken cancellationToken)
    {
        var transaction = db.Database.CurrentTransaction ?? await db.Database.BeginTransactionAsync(cancellationToken);
        return (db.Database.GetDbConnection(), transaction.GetDbTransaction());
    }

    public async Task<AccessGrant?> ValidateAccessAsync(string rawToken, CancellationToken cancellationToken)
    {
        if (!rawToken.StartsWith(LinkingCrypto.AccessTokenPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var now = clock.GetUtcNow();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var grant = await connection.QuerySingleOrDefaultAsync<GrantRow>(new CommandDefinition(
            """
            select t.link_id, t.scopes, l.agent_id, l.customer_ref, l.sealed_profile, l.last_used_at
            from oauth_tokens t
            join identity_links l on l.id = t.link_id
            join oauth_clients c on c.id = t.client_id
            where t.token_hash = @hash and t.kind = 'access' and t.revoked_at is null and t.expires_at > @now
              and l.revoked_at is null and c.disabled_at is null
            """,
            new { hash = LinkingCrypto.Sha256Hex(rawToken), now },
            cancellationToken: cancellationToken));
        if (grant is null)
        {
            return null;
        }

        if (grant.LastUsedAt is null || now - grant.LastUsedAt > LastUsedGranularity)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "update identity_links set last_used_at = @now where id = @id", new { now, id = grant.LinkId }, cancellationToken: cancellationToken));
        }

        return new AccessGrant(new IdentityLinkId(grant.LinkId), grant.AgentId, grant.CustomerRef, grant.Scopes, grant.SealedProfile);
    }

    public async Task<IdentityLinkId?> RevokeAsync(string rawToken, OAuthClientId clientId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var revoked = await connection.QuerySingleOrDefaultAsync<RevokedRow>(new CommandDefinition(
            """
            update oauth_tokens set revoked_at = coalesce(revoked_at, @now)
            where token_hash = @hash and client_id = @client
            returning link_id, kind
            """,
            new { hash = LinkingCrypto.Sha256Hex(rawToken), client = clientId.Value, now = clock.GetUtcNow() },
            cancellationToken: cancellationToken));
        if (revoked is not { Kind: OAuthToken.Refresh })
        {
            return null;
        }

        // A refresh token takes every token of its link with it (UCP identity linking, Token Revocation). At once:
        // the platform asked for exactly this, whatever happens to the link's own record afterwards.
        await connection.ExecuteAsync(new CommandDefinition(
            "update oauth_tokens set revoked_at = @now where link_id = @link and revoked_at is null",
            new { link = revoked.LinkId, now = clock.GetUtcNow() },
            cancellationToken: cancellationToken));
        return new IdentityLinkId(revoked.LinkId);
    }

    public async Task RevokeLinkTokensAsync(IdentityLinkId linkId, CancellationToken cancellationToken)
    {
        // In a transaction the unit of work commits with its own changes (UnitOfWork.SaveChangesAsync). Revoked on a
        // connection of its own, as it once was, a failed save left the link with its old tokens gone and no new ones.
        if (db.Database.CurrentTransaction is null)
        {
            await db.Database.BeginTransactionAsync(cancellationToken);
        }

        var now = clock.GetUtcNow();
        await db.OAuthTokens.Where(t => t.LinkId == linkId && t.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    private sealed class UsedRow
    {
        public Guid LinkId { get; init; }

        public DateTimeOffset ConsumedAt { get; init; }

        public DateTimeOffset? RevokedAt { get; init; }

        public string? SealedSuccessor { get; init; }
    }

    private sealed class TokenRow
    {
        public Guid Id { get; init; }

        public Guid LinkId { get; init; }

        public string[] Scopes { get; init; } = [];
    }

    private sealed class GrantRow
    {
        public Guid LinkId { get; init; }

        public string[] Scopes { get; init; } = [];

        public Guid AgentId { get; init; }

        public required string CustomerRef { get; init; }

        public required string SealedProfile { get; init; }

        public DateTimeOffset? LastUsedAt { get; init; }
    }

    private sealed class RevokedRow
    {
        public Guid LinkId { get; init; }

        public required string Kind { get; init; }
    }
}
