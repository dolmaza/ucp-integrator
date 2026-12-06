using System.Collections.Concurrent;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors;

internal sealed class InMemoryKeyVault : IKeyVault
{
    private readonly ConcurrentDictionary<string, ConnectorSecret> _secrets = new(StringComparer.Ordinal);

    public Task<string?> GetSecretAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(_secrets.TryGetValue(name, out var secret) ? secret.Value : null);

    public Task<ConnectorSecret?> GetConnectorSecretAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(_secrets.TryGetValue(name, out var secret) ? secret : null);

    public Task SetSecretAsync(string name, string value, CancellationToken cancellationToken)
    {
        _secrets.AddOrUpdate(name, _ => new ConnectorSecret(value, []), (_, existing) => existing with { Value = value });
        return Task.CompletedTask;
    }

    public Task<bool> BindSecretAsync(string name, IReadOnlyList<string> allowedHosts, CancellationToken cancellationToken)
    {
        if (!_secrets.TryGetValue(name, out var existing))
        {
            return Task.FromResult(false);
        }

        _secrets[name] = existing with { AllowedHosts = allowedHosts };
        return Task.FromResult(true);
    }

    public Task<bool> DeleteSecretAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(_secrets.TryRemove(name, out _));

    public Task<IReadOnlyList<SecretMetadata>> ListSecretsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SecretMetadata>>([.. _secrets.Select(s => new SecretMetadata(s.Key, DateTimeOffset.UnixEpoch, s.Value.AllowedHosts))]);

    /// <summary>Stores a secret bound to <paramref name="hosts"/>; the tests' stand-in platforms listen on loopback.</summary>
    public void Set(string name, string value, params string[] hosts) =>
        _secrets[name] = new ConnectorSecret(value, hosts.Length > 0 ? hosts : ["localhost", "127.0.0.1"]);
}
