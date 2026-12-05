using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Domain.SigningKeys;

namespace UcpIntegrator.Infrastructure.Security.SigningKeys;

/// <summary>
/// Keeps the active private key in memory for a minute at a time. Another instance's rotation therefore reaches this
/// one within a minute, well inside the grace period the retired key stays published for.
/// </summary>
internal sealed partial class SigningKeyProvider(IServiceScopeFactory scopes, TimeProvider clock, ILogger<SigningKeyProvider> logger)
    : ISigningKeyProvider, IDisposable
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MissingLifetime = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _loading = new(1, 1);
    private volatile Loaded? _loaded;

    public async Task<IActiveSigningKey?> GetActiveAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (_loaded is { } fresh && fresh.ExpiresAt > now)
        {
            return fresh.Key;
        }

        await _loading.WaitAsync(cancellationToken);
        try
        {
            if (_loaded is { } loaded && loaded.ExpiresAt > now)
            {
                return loaded.Key;
            }

            await using var scope = scopes.CreateAsyncScope();
            var active = await scope.ServiceProvider.GetRequiredService<ISigningKeyRepository>().GetActiveAsync(cancellationToken);
            var key = active is null
                ? null
                : await scope.ServiceProvider.GetRequiredService<VaultSigningKeyMaterial>().LoadAsync(active.Id, cancellationToken);
            if (active is not null && key is null)
            {
                LogMissingPrivateKey(logger, active.Id);
            }

            // The key it replaces is left to the finalizer: a request may still be signing with it.
            _loaded = new Loaded(key is null ? null : new ActiveKey(active!.Id, key), now + (key is null ? MissingLifetime : Lifetime));
            return _loaded.Key;
        }
        finally
        {
            _loading.Release();
        }
    }

    public void Reset() => _loaded = null;

    public void Dispose()
    {
        _loaded?.Key?.Dispose();
        _loading.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The active signing key {KeyId} has no private key in the vault; responses go out unsigned. Rotate the key.")]
    private static partial void LogMissingPrivateKey(ILogger logger, string keyId);

    private sealed record Loaded(ActiveKey? Key, DateTimeOffset ExpiresAt);

    private sealed class ActiveKey(string keyId, ECDsa key) : IActiveSigningKey, IDisposable
    {
        private readonly Lock _lock = new();
        private bool _disposed;

        public string KeyId { get; } = keyId;

        public byte[] Sign(ReadOnlySpan<byte> data)
        {
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                key.Dispose();
            }
        }
    }
}
