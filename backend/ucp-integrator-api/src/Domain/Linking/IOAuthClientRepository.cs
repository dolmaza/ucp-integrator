namespace UcpIntegrator.Domain.Linking;

public interface IOAuthClientRepository
{
    Task<OAuthClient?> GetAsync(OAuthClientId id, CancellationToken cancellationToken);

    void Add(OAuthClient client);
}
