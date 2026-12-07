using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Security.KeyVault;

/// <summary>
/// The sealing layer under every vault (ADR-0007): values sealed with AES-256-GCM in Postgres under a master key kept
/// outside the database, the name bound in as associated data. It has no notion of who may read what; the facades
/// over it do.
/// </summary>
internal sealed partial class VaultStore
{
    /// <summary>Names the gateway keeps for itself. <see cref="IKeyVault"/> can neither read, list nor write them.</summary>
    public const string ReservedPrefix = "system:";

    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly UcpIntegratorDbContext _db;
    private readonly TimeProvider _clock;
    private readonly ILogger<VaultStore> _logger;
    private readonly MasterKeyRing _ring;

    public VaultStore(UcpIntegratorDbContext db, MasterKeyRing ring, TimeProvider clock, ILogger<VaultStore> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
        _ring = ring;
    }

    public static bool IsReserved(string name) => name.StartsWith(ReservedPrefix, StringComparison.Ordinal);

    public async Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken) =>
        (await GetBoundAsync(name, cancellationToken))?.Plaintext;

    public async Task<(byte[] Plaintext, IReadOnlyList<string> AllowedHosts)?> GetBoundAsync(string name, CancellationToken cancellationToken)
    {
        var secret = await _db.VaultSecrets.AsNoTracking().SingleOrDefaultAsync(s => s.Name == name, cancellationToken);
        if (secret is null)
        {
            return null;
        }

        if (Open(secret) is { } plaintext)
        {
            return (plaintext, secret.AllowedHosts);
        }

        LogUnreadable(_logger, name);
        return null;
    }

    /// <summary>
    /// With the key the secret names; a secret from before key ids were written is tried against every key held.
    /// </summary>
    private byte[]? Open(VaultSecret secret)
    {
        IEnumerable<MasterKey> candidates = secret.KeyId is null ? _ring.All : _ring.Find(secret.KeyId) is { } named ? [named] : [];
        foreach (var key in candidates)
        {
            try
            {
                var plaintext = new byte[secret.Ciphertext.Length];
                using var aes = new AesGcm(key.Bytes, TagBytes);
                aes.Decrypt(secret.Nonce, secret.Ciphertext, secret.Tag, plaintext, Encoding.UTF8.GetBytes(secret.Name));
                return plaintext;
            }
            catch (AuthenticationTagMismatchException)
            {
            }
        }

        return null;
    }

    /// <summary>
    /// Seals every secret that is not under the current key again under it (security review M8). A secret no held
    /// key opens is left as it is and counted.
    /// </summary>
    public async Task<(int Resealed, int Unreadable)> ResealAsync(CancellationToken cancellationToken)
    {
        var current = _ring.Current.Id;
        var stale = await _db.VaultSecrets.Where(s => s.KeyId != current).ToListAsync(cancellationToken);
        var unreadable = 0;
        foreach (var secret in stale)
        {
            if (Open(secret) is not { } plaintext)
            {
                unreadable++;
                continue;
            }

            Seal(secret, plaintext);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return (stale.Count - unreadable, unreadable);
    }

    /// <summary>How many secrets each key seals; the empty id stands for secrets from before ids were written.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CountByKeyAsync(CancellationToken cancellationToken) =>
        await _db.VaultSecrets.GroupBy(s => s.KeyId ?? string.Empty).ToDictionaryAsync(g => g.Key, g => g.Count(), cancellationToken);

    private void Seal(VaultSecret secret, ReadOnlySpan<byte> plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagBytes];
        using (var aes = new AesGcm(_ring.Current.Bytes, TagBytes))
        {
            aes.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes(secret.Name));
        }

        secret.Nonce = nonce;
        secret.Ciphertext = ciphertext;
        secret.Tag = tag;
        secret.KeyId = _ring.Current.Id;
    }

    public async Task SetAsync(string name, ReadOnlyMemory<byte> plaintext, CancellationToken cancellationToken)
    {
        var secret = await _db.VaultSecrets.SingleOrDefaultAsync(s => s.Name == name, cancellationToken);
        if (secret is null)
        {
            secret = new VaultSecret { Name = name, Nonce = [], Ciphertext = [], Tag = [] };
            _db.VaultSecrets.Add(secret);
        }

        Seal(secret, plaintext.Span);
        secret.UpdatedAt = _clock.GetUtcNow();

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> BindAsync(string name, IReadOnlyList<string> allowedHosts, CancellationToken cancellationToken)
    {
        var existing = await _db.VaultSecrets.SingleOrDefaultAsync(s => s.Name == name, cancellationToken);
        if (existing is null)
        {
            return false;
        }

        existing.AllowedHosts = [.. allowedHosts];
        existing.UpdatedAt = _clock.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(string name, CancellationToken cancellationToken) =>
        await _db.VaultSecrets.Where(s => s.Name == name).ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task<IReadOnlyList<SecretMetadata>> ListAsync(CancellationToken cancellationToken)
    {
        var secrets = await _db.VaultSecrets.AsNoTracking()
            .Where(s => !s.Name.StartsWith(ReservedPrefix))
            .OrderBy(s => s.Name)
            .ToListAsync(cancellationToken);
        return [.. secrets.Select(s => new SecretMetadata(s.Name, s.UpdatedAt, s.AllowedHosts))];
    }

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Vault secret {Name} cannot be decrypted with the configured master key; it is treated as missing.")]
    private static partial void LogUnreadable(ILogger logger, string name);
}
