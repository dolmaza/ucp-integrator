using System.Collections.Concurrent;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors;

internal sealed class InMemoryKeyVault : IKeyVault
{
    private readonly ConcurrentDictionary<string, string> _secrets = new(StringComparer.Ordinal);

    public Task<string?> GetSecretAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(_secrets.TryGetValue(name, out var value) ? value : null);

    public Task SetSecretAsync(string name, string value, CancellationToken cancellationToken)
    {
        _secrets[name] = value;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteSecretAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(_secrets.TryRemove(name, out _));

    public Task<IReadOnlyList<SecretMetadata>> ListSecretsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SecretMetadata>>([.. _secrets.Keys.Select(n => new SecretMetadata(n, DateTimeOffset.UnixEpoch))]);

    public void Set(string name, string value) => _secrets[name] = value;
}
