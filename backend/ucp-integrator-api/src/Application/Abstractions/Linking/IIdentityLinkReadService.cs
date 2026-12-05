namespace UcpIntegrator.Application.Abstractions.Linking;

public interface IIdentityLinkReadService
{
    Task<IReadOnlyList<OAuthClientRow>> ListClientsAsync(CancellationToken cancellationToken);

    /// <param name="activeOnly">Leave out revoked links.</param>
    Task<IReadOnlyList<IdentityLinkRow>> ListLinksAsync(bool activeOnly, int limit, CancellationToken cancellationToken);
}

public sealed record OAuthClientRow(
    Guid Id, string Name, Guid AgentId, string AgentName, string AgentProfileUrl, string[] RedirectUris, bool Confidential, DateTimeOffset CreatedAt,
    DateTimeOffset? DisabledAt, int Revision, int ActiveLinks);

public sealed record IdentityLinkRow(
    Guid Id, Guid ClientId, string ClientName, string AgentName, string CustomerRef, string MaskedPhone, string[] Scopes, DateTimeOffset LinkedAt,
    DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt, string? RevokedReason);
