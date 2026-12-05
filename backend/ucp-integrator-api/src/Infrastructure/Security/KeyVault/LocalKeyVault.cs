using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Security.KeyVault;

/// <summary>The default vault (ADR-0007): secrets sealed with AES-256-GCM in Postgres under a master key kept outside the database.</summary>
internal sealed partial class LocalKeyVault : IKeyVault
{
    /// <summary>Development only, so local secrets survive restarts. Never valid outside Development.</summary>
    private const string DevelopmentMasterKey = "dWNwLWludGVncmF0b3ItZGV2LW9ubHktbWFzdGVyLWs=";

    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly UcpIntegratorDbContext _db;
    private readonly TimeProvider _clock;
    private readonly ILogger<LocalKeyVault> _logger;
    private readonly byte[] _key;

    public LocalKeyVault(
        UcpIntegratorDbContext db, IOptions<KeyVaultOptions> options, IHostEnvironment environment, TimeProvider clock, ILogger<LocalKeyVault> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
        _key = Convert.FromBase64String(options.Value.MasterKey ?? (environment.IsDevelopment()
            ? DevelopmentMasterKey
            : throw new InvalidOperationException($"{KeyVaultOptions.SectionName}:{nameof(KeyVaultOptions.MasterKey)} must be configured.")));
    }

    public static bool IsValidMasterKey(string? value)
    {
        Span<byte> buffer = stackalloc byte[64];
        return Convert.TryFromBase64String(value ?? string.Empty, buffer, out var written) && written == 32;
    }

    public async Task<string?> GetSecretAsync(string name, CancellationToken cancellationToken)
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
            return Encoding.UTF8.GetString(plaintext);
        }
        catch (AuthenticationTagMismatchException)
        {
            LogUnreadable(_logger, name);
            return null;
        }
    }

    public async Task SetSecretAsync(string name, string value, CancellationToken cancellationToken)
    {
        var plaintext = Encoding.UTF8.GetBytes(value);
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagBytes];
        using (var aes = new AesGcm(_key, TagBytes))
        {
            aes.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes(name));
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

    public async Task<bool> DeleteSecretAsync(string name, CancellationToken cancellationToken) =>
        await _db.VaultSecrets.Where(s => s.Name == name).ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task<IReadOnlyList<SecretMetadata>> ListSecretsAsync(CancellationToken cancellationToken) =>
        await _db.VaultSecrets.AsNoTracking().OrderBy(s => s.Name)
            .Select(s => new SecretMetadata(s.Name, s.UpdatedAt))
            .ToListAsync(cancellationToken);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Vault secret {Name} cannot be decrypted with the configured master key; it is treated as missing.")]
    private static partial void LogUnreadable(ILogger logger, string name);
}
