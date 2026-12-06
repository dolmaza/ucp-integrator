namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>
/// Holds credentials encrypted at rest (ADR-0007). Values are write-only from the admin API's point of view:
/// they are read back only by the code that needs them, never returned to a client.
/// </summary>
public interface IKeyVault
{
    /// <summary>
    /// The value, for the gateway's own use (its SMS provider key, the platform webhook secret). Never for a connector:
    /// a connector's secret comes from <see cref="GetConnectorSecretAsync"/>, with the hosts it may go to.
    /// </summary>
    Task<string?> GetSecretAsync(string name, CancellationToken cancellationToken);

    /// <summary>The value and the hosts the secret is bound to; the caller sends it nowhere else.</summary>
    Task<ConnectorSecret?> GetConnectorSecretAsync(string name, CancellationToken cancellationToken);

    /// <summary>Stores or replaces the value. A new secret is bound to no host; a replaced one keeps its hosts.</summary>
    Task SetSecretAsync(string name, string value, CancellationToken cancellationToken);

    /// <summary>Replaces the hosts an existing secret may be sent to (already normalized by <see cref="SecretHosts"/>).</summary>
    /// <returns>False when there is no such secret.</returns>
    Task<bool> BindSecretAsync(string name, IReadOnlyList<string> allowedHosts, CancellationToken cancellationToken);

    Task<bool> DeleteSecretAsync(string name, CancellationToken cancellationToken);

    Task<IReadOnlyList<SecretMetadata>> ListSecretsAsync(CancellationToken cancellationToken);
}
