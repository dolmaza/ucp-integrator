using System.Text;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Infrastructure.Security.KeyVault;

/// <summary>
/// The default vault for credentials (ADR-0007), over <see cref="VaultStore"/>. Names in the reserved
/// <see cref="VaultStore.ReservedPrefix"/> namespace do not exist as far as it is concerned: a connector's
/// <c>secretRef</c> or an admin call can never read, list, replace or delete the gateway's own keys.
/// </summary>
internal sealed class LocalKeyVault(VaultStore store) : IKeyVault
{
    public async Task<string?> GetSecretAsync(string name, CancellationToken cancellationToken) =>
        VaultStore.IsReserved(name) || await store.GetAsync(name, cancellationToken) is not { } plaintext
            ? null
            : Encoding.UTF8.GetString(plaintext);

    public async Task<ConnectorSecret?> GetConnectorSecretAsync(string name, CancellationToken cancellationToken) =>
        VaultStore.IsReserved(name) || await store.GetBoundAsync(name, cancellationToken) is not { } bound
            ? null
            : new ConnectorSecret(Encoding.UTF8.GetString(bound.Plaintext), bound.AllowedHosts);

    public Task SetSecretAsync(string name, string value, CancellationToken cancellationToken) =>
        VaultStore.IsReserved(name)
            ? throw new ArgumentException($"Secret names starting with '{VaultStore.ReservedPrefix}' are reserved.", nameof(name))
            : store.SetAsync(name, Encoding.UTF8.GetBytes(value), cancellationToken);

    public async Task<bool> BindSecretAsync(string name, IReadOnlyList<string> allowedHosts, CancellationToken cancellationToken) =>
        !VaultStore.IsReserved(name) && await store.BindAsync(name, allowedHosts, cancellationToken);

    public async Task<bool> DeleteSecretAsync(string name, CancellationToken cancellationToken) =>
        !VaultStore.IsReserved(name) && await store.DeleteAsync(name, cancellationToken);

    public Task<IReadOnlyList<SecretMetadata>> ListSecretsAsync(CancellationToken cancellationToken) => store.ListAsync(cancellationToken);
}
