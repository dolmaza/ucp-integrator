using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Linking;

/// <summary>
/// Issues tokens into the request's unit of work (so they commit with the link they belong to) and checks, consumes
/// and revokes them with single statements, so two redemptions of one refresh token can never both succeed.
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

    public async Task<RefreshRedemption> RedeemRefreshAsync(string rawToken, OAuthClientId clientId, CancellationToken cancellationToken)
    {
        if (!rawToken.StartsWith(LinkingCrypto.RefreshTokenPrefix, StringComparison.Ordinal))
        {
            return new RefreshRedemption.Rejected();
        }

        var hash = LinkingCrypto.Sha256Hex(rawToken);
        var now = clock.GetUtcNow();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var consumed = await connection.QuerySingleOrDefaultAsync<TokenRow>(new CommandDefinition(
            """
            update oauth_tokens set consumed_at = @now
            where token_hash = @hash and kind = 'refresh' and client_id = @client
              and consumed_at is null and revoked_at is null and expires_at > @now
            returning link_id, scopes
            """,
            new { hash, client = clientId.Value, now },
            cancellationToken: cancellationToken));
        if (consumed is not null)
        {
            return new RefreshRedemption.Redeemed(new IdentityLinkId(consumed.LinkId), consumed.Scopes);
        }

        // Already exchanged once: whoever holds it now may not be the platform.
        var reused = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            "select link_id from oauth_tokens where token_hash = @hash and kind = 'refresh' and client_id = @client and consumed_at is not null",
            new { hash, client = clientId.Value },
            cancellationToken: cancellationToken));
        return reused is { } link ? new RefreshRedemption.Reused(new IdentityLinkId(link)) : new RefreshRedemption.Rejected();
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

        // A refresh token takes every token of its link with it (UCP identity linking, Token Revocation).
        await RevokeLinkTokensAsync(new IdentityLinkId(revoked.LinkId), cancellationToken);
        return new IdentityLinkId(revoked.LinkId);
    }

    public async Task RevokeLinkTokensAsync(IdentityLinkId linkId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "update oauth_tokens set revoked_at = @now where link_id = @link and revoked_at is null",
            new { link = linkId.Value, now = clock.GetUtcNow() },
            cancellationToken: cancellationToken));
    }

    private sealed class TokenRow
    {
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
