using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Linking;

internal sealed class IdentityLinkingSettingsRepository(UcpIntegratorDbContext db) : IIdentityLinkingSettingsRepository
{
    public Task<IdentityLinkingSettings?> GetAsync(CancellationToken cancellationToken) =>
        db.IdentityLinkingSettings.OrderBy(s => s.Id).FirstOrDefaultAsync(cancellationToken);

    public void Add(IdentityLinkingSettings settings) => db.IdentityLinkingSettings.Add(settings);
}

internal sealed class OAuthClientRepository(UcpIntegratorDbContext db) : IOAuthClientRepository
{
    public Task<OAuthClient?> GetAsync(OAuthClientId id, CancellationToken cancellationToken) =>
        db.OAuthClients.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Add(OAuthClient client) => db.OAuthClients.Add(client);
}

internal sealed class AuthorizationRequestRepository(UcpIntegratorDbContext db) : IAuthorizationRequestRepository
{
    public Task<AuthorizationRequest?> GetAsync(AuthorizationRequestId id, CancellationToken cancellationToken) =>
        db.AuthorizationRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<AuthorizationRequest?> FindByCodeHashAsync(string codeHash, CancellationToken cancellationToken) =>
        db.AuthorizationRequests.FirstOrDefaultAsync(r => r.CodeHash == codeHash, cancellationToken);

    public Task ReloadAsync(AuthorizationRequest request, CancellationToken cancellationToken) =>
        db.Entry(request).ReloadAsync(cancellationToken);

    public void Add(AuthorizationRequest request) => db.AuthorizationRequests.Add(request);
}

internal sealed class IdentityLinkRepository(UcpIntegratorDbContext db) : IIdentityLinkRepository
{
    public Task<IdentityLink?> GetAsync(IdentityLinkId id, CancellationToken cancellationToken) =>
        db.IdentityLinks.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<IdentityLink?> FindActiveAsync(OAuthClientId clientId, string customerRef, CancellationToken cancellationToken) =>
        db.IdentityLinks.FirstOrDefaultAsync(l => l.ClientId == clientId && l.CustomerRef == customerRef && l.RevokedAt == null, cancellationToken);

    public void Add(IdentityLink link) => db.IdentityLinks.Add(link);
}
