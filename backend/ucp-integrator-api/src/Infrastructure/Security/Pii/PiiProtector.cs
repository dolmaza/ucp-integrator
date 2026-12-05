using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using UcpIntegrator.Infrastructure.Security.KeyVault;

namespace UcpIntegrator.Infrastructure.Security.Pii;

/// <summary>
/// Field-level encryption for stored values that can carry personal data (ADR-0007): AES-256-GCM under a key derived
/// from the vault master key with HKDF, so the database alone never reveals them. The field's purpose is bound in as
/// associated data, so a sealed value cannot be moved to another column and still open.
/// </summary>
internal sealed class PiiProtector
{
    private const string Version = "pii1:";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly byte[] _key;
    private readonly byte[] _hashKey;

    public PiiProtector(IOptions<KeyVaultOptions> options, IHostEnvironment environment)
    {
        var master = VaultStore.MasterKey(options.Value, environment);
        _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, 32, salt: [], info: Encoding.UTF8.GetBytes("ucp-integrator/pii-field/v1"));
        _hashKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, 32, salt: [], info: Encoding.UTF8.GetBytes("ucp-integrator/pii-hash/v1"));
    }

    /// <summary>
    /// HMAC-SHA256 of a low-entropy value (a phone, a one-time code) under a key derived from the master key, with the
    /// purpose bound in: equal values hash equally, and a copy of the database cannot be brute-forced without the key.
    /// </summary>
    public string KeyedHash(string value, string purpose) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(_hashKey, Encoding.UTF8.GetBytes(purpose + "\0" + value)));

    public string Seal(string plaintext, string purpose)
    {
        var data = Encoding.UTF8.GetBytes(plaintext);
        var sealedBytes = new byte[NonceBytes + TagBytes + data.Length];
        var nonce = sealedBytes.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using (var aes = new AesGcm(_key, TagBytes))
        {
            aes.Encrypt(nonce, data, sealedBytes.AsSpan(NonceBytes + TagBytes), sealedBytes.AsSpan(NonceBytes, TagBytes), Encoding.UTF8.GetBytes(purpose));
        }

        return Version + Convert.ToBase64String(sealedBytes);
    }

    /// <returns>Null when the value is not sealed by this key for this purpose.</returns>
    public string? Open(string sealedText, string purpose)
    {
        if (!sealedText.StartsWith(Version, StringComparison.Ordinal))
        {
            return null;
        }

        byte[] sealedBytes;
        try
        {
            sealedBytes = Convert.FromBase64String(sealedText[Version.Length..]);
        }
        catch (FormatException)
        {
            return null;
        }

        if (sealedBytes.Length < NonceBytes + TagBytes)
        {
            return null;
        }

        var plaintext = new byte[sealedBytes.Length - NonceBytes - TagBytes];
        try
        {
            using var aes = new AesGcm(_key, TagBytes);
            aes.Decrypt(
                sealedBytes.AsSpan(0, NonceBytes), sealedBytes.AsSpan(NonceBytes + TagBytes), sealedBytes.AsSpan(NonceBytes, TagBytes), plaintext,
                Encoding.UTF8.GetBytes(purpose));
            return Encoding.UTF8.GetString(plaintext);
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
    }
}
