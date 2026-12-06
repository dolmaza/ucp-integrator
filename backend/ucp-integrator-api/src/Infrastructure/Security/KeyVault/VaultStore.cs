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

    /// <summary>Development only, so local secrets survive restarts. Never valid outside Development.</summary>
    private const string DevelopmentMasterKey = "dWNwLWludGVncmF0b3ItZGV2LW9ubHktbWFzdGVyLWs=";

    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly UcpIntegratorDbContext _db;
    private readonly TimeProvider _clock;
    private readonly ILogger<VaultStore> _logger;
    private readonly byte[] _key;

    public VaultStore(
        UcpIntegratorDbContext db, IOptions<KeyVaultOptions> options, IHostEnvironment environment, TimeProvider clock, ILogger<VaultStore> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
        _key = MasterKey(options.Value, environment);
    }

    public static byte[] MasterKey(KeyVaultOptions options, IHostEnvironment environment) =>
        Convert.FromBase64String(options.MasterKey ?? (environment.IsDevelopment()
            ? DevelopmentMasterKey
            : throw new InvalidOperationException($"{KeyVaultOptions.SectionName}:{nameof(KeyVaultOptions.MasterKey)} must be configured.")));

    public static bool IsValidMasterKey(string? value)
    {
        Span<byte> buffer = stackalloc byte[64];
        return Convert.TryFromBase64String(value ?? string.Empty, buffer, out var written) && written == 32;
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

        try
        {
            var plaintext = new byte[secret.Ciphertext.Length];
            using var aes = new AesGcm(_key, TagBytes);
            aes.Decrypt(secret.Nonce, secret.Ciphertext, secret.Tag, plaintext, Encoding.UTF8.GetBytes(name));
            return (plaintext, secret.AllowedHosts);
        }
        catch (AuthenticationTagMismatchException)
        {
            LogUnreadable(_logger, name);
            return null;
        }
    }

    public async Task SetAsync(string name, ReadOnlyMemory<byte> plaintext, CancellationToken cancellationToken)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagBytes];
        using (var aes = new AesGcm(_key, TagBytes))
        {
            aes.Encrypt(nonce, plaintext.Span, ciphertext, tag, Encoding.UTF8.GetBytes(name));
        }

        var existing = await _db.VaultSecrets.SingleOrDefaultAsync(s => s.Name == name, cancellationToken);
        if (existing is null)
        {
            _db.VaultSecrets.Add(new VaultSecret { Name = name, Nonce = nonce, Ciphertext = ciphertext, Tag = tag, UpdatedAt = _clock.GetUtcNow() });
        }
        else
        {
            existing.Nonce = nonce;
            existing.Ciphertext = ciphertext;
            existing.Tag = tag;
            existing.UpdatedAt = _clock.GetUtcNow();
        }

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
