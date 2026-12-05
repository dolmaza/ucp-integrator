namespace UcpIntegrator.Domain.SigningKeys;

public interface ISigningKeyRepository
{
    Task<SigningKey?> GetAsync(string keyId, CancellationToken cancellationToken);

    Task<SigningKey?> GetActiveAsync(CancellationToken cancellationToken);

    void Add(SigningKey key);
}
