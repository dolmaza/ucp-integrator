namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>
/// Holds credentials encrypted at rest (ADR-0007). Values are write-only from the admin API's point of view:
/// they are read back only by the code that needs them, never returned to a client.
/// </summary>
public interface IKeyVault
{
    Task<string?> GetSecretAsync(string name, CancellationToken cancellationToken);

    Task SetSecretAsync(string name, string value, CancellationToken cancellationToken);

    Task<bool> DeleteSecretAsync(string name, CancellationToken cancellationToken);

    Task<IReadOnlyList<SecretMetadata>> ListSecretsAsync(CancellationToken cancellationToken);
}
