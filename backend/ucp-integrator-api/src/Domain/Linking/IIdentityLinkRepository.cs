namespace UcpIntegrator.Domain.Linking;

public interface IIdentityLinkRepository
{
    Task<IdentityLink?> GetAsync(IdentityLinkId id, CancellationToken cancellationToken);

    /// <summary>The active link of a customer to a client, if any.</summary>
    Task<IdentityLink?> FindActiveAsync(OAuthClientId clientId, string customerRef, CancellationToken cancellationToken);

    void Add(IdentityLink link);
}
