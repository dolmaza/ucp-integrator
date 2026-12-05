using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Linking;

namespace UcpIntegrator.Infrastructure.Linking;

internal sealed class IdentityLinkReadService(NpgsqlDataSource dataSource) : IIdentityLinkReadService
{
    public async Task<IReadOnlyList<OAuthClientRow>> ListClientsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<ClientRow>(new CommandDefinition(
            """
            select c.id, c.name, c.agent_id, a.name as agent_name, a.profile_url as agent_profile_url, c.redirect_uris, c.confidential,
                   c.created_at, c.disabled_at, c.revision,
                   (select count(*)::int from identity_links l where l.client_id = c.id and l.revoked_at is null) as active_links
            from oauth_clients c
            join agents a on a.id = c.agent_id
            order by c.created_at
            """,
            cancellationToken: cancellationToken));
        return [.. rows.Select(r => new OAuthClientRow(
            r.Id, r.Name, r.AgentId, r.AgentName ?? r.AgentProfileUrl, r.AgentProfileUrl, r.RedirectUris, r.Confidential, r.CreatedAt, r.DisabledAt, r.Revision,
            r.ActiveLinks))];
    }

    public async Task<IReadOnlyList<IdentityLinkRow>> ListLinksAsync(bool activeOnly, int limit, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<LinkRow>(new CommandDefinition(
            """
            select l.id, l.client_id, c.name as client_name, a.name as agent_name, l.customer_ref, l.masked_phone, l.scopes, l.linked_at,
                   l.last_used_at, l.revoked_at, l.revoked_reason
            from identity_links l
            join oauth_clients c on c.id = l.client_id
            join agents a on a.id = l.agent_id
            where not @activeOnly or l.revoked_at is null
            order by l.linked_at desc
            limit @limit
            """,
            new { activeOnly, limit },
            cancellationToken: cancellationToken));
        return [.. rows.Select(r => new IdentityLinkRow(
            r.Id, r.ClientId, r.ClientName, r.AgentName ?? string.Empty, r.CustomerRef, r.MaskedPhone, r.Scopes, r.LinkedAt, r.LastUsedAt, r.RevokedAt,
            r.RevokedReason))];
    }

    private sealed class ClientRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public Guid AgentId { get; init; }

        public string? AgentName { get; init; }

        public string AgentProfileUrl { get; init; } = string.Empty;

        public string[] RedirectUris { get; init; } = [];

        public bool Confidential { get; init; }

        public DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset? DisabledAt { get; init; }

        public int Revision { get; init; }

        public int ActiveLinks { get; init; }
    }

    private sealed class LinkRow
    {
        public Guid Id { get; init; }

        public Guid ClientId { get; init; }

        public string ClientName { get; init; } = string.Empty;

        public string? AgentName { get; init; }

        public string CustomerRef { get; init; } = string.Empty;

        public string MaskedPhone { get; init; } = string.Empty;

        public string[] Scopes { get; init; } = [];

        public DateTimeOffset LinkedAt { get; init; }

        public DateTimeOffset? LastUsedAt { get; init; }

        public DateTimeOffset? RevokedAt { get; init; }

        public string? RevokedReason { get; init; }
    }
}
