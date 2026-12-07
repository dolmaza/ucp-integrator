using System.Security.Cryptography;
using System.Text;
using UcpIntegrator.Infrastructure.Security.KeyVault;

namespace UcpIntegrator.Infrastructure.Security.Pii;

/// <summary>
/// Field-level encryption for stored values that can carry personal data (ADR-0007): AES-256-GCM under a key derived
/// from the vault master key with HKDF, so the database alone never reveals them. The field's purpose is bound in as
/// associated data, so a sealed value cannot be moved to another column and still open.
/// </summary>
/// <remarks>
/// A sealed value names the master key that sealed it (<c>pii2:&lt;key id&gt;:…</c>), so a previous key can go on
/// opening its values while they are sealed again under the current one (security review M8). Values written before
/// that (<c>pii1:…</c>) name no key and are tried against every key held.
/// </remarks>
internal sealed class PiiProtector
{
    private const string Legacy = "pii1:";
    private const string Versioned = "pii2:";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly MasterKeyRing _ring;
    private readonly Dictionary<string, byte[]> _keys;
    private readonly byte[] _hashKey;

    public PiiProtector(MasterKeyRing ring)
    {
        _ring = ring;
        _keys = ring.All.ToDictionary(
            k => k.Id,
            k => HKDF.DeriveKey(HashAlgorithmName.SHA256, k.Bytes, 32, salt: [], info: Encoding.UTF8.GetBytes("ucp-integrator/pii-field/v1")),
            StringComparer.Ordinal);
        _hashKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, ring.Current.Bytes, 32, salt: [], info: Encoding.UTF8.GetBytes("ucp-integrator/pii-hash/v1"));
    }

    /// <summary>What every value sealed under the current key starts with.</summary>
    public string CurrentPrefix => $"{Versioned}{_ring.Current.Id}:";

    /// <summary>The id of the key that sealed the value; null for a value from before ids were written, or not a sealed value.</summary>
    public static string? KeyIdOf(string sealedText) =>
        sealedText.StartsWith(Versioned, StringComparison.Ordinal) && sealedText.IndexOf(':', Versioned.Length) is > 0 and var end
            ? sealedText[Versioned.Length..end]
            : null;

    /// <summary>
    /// HMAC-SHA256 of a low-entropy value (a phone, a one-time code) under a key derived from the current master key,
    /// with the purpose bound in: equal values hash equally, and a copy of the database cannot be brute-forced without
    /// the key. A hash cannot be opened and sealed again: after a rotation it has to be made again from the value.
    /// </summary>
    public string KeyedHash(string value, string purpose) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(_hashKey, Encoding.UTF8.GetBytes(purpose + "\0" + value)));

    public string Seal(string plaintext, string purpose)
    {
        var data = Encoding.UTF8.GetBytes(plaintext);
        var sealedBytes = new byte[NonceBytes + TagBytes + data.Length];
        var nonce = sealedBytes.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using (var aes = new AesGcm(_keys[_ring.Current.Id], TagBytes))
        {
            aes.Encrypt(nonce, data, sealedBytes.AsSpan(NonceBytes + TagBytes), sealedBytes.AsSpan(NonceBytes, TagBytes), Encoding.UTF8.GetBytes(purpose));
        }

        return CurrentPrefix + Convert.ToBase64String(sealedBytes);
    }

    /// <returns>Null when the value is not sealed by a key this process holds, for this purpose.</returns>
    public string? Open(string sealedText, string purpose)
    {
        if (KeyIdOf(sealedText) is { } keyId)
        {
            return _keys.TryGetValue(keyId, out var key)
                ? Open(key, sealedText[(Versioned.Length + keyId.Length + 1)..], purpose)
                : null;
        }

        if (!sealedText.StartsWith(Legacy, StringComparison.Ordinal))
        {
            return null;
        }

        foreach (var held in _ring.All)
        {
            if (Open(_keys[held.Id], sealedText[Legacy.Length..], purpose) is { } plaintext)
            {
                return plaintext;
            }
        }

        return null;
    }

    private static string? Open(byte[] key, string base64, string purpose)
    {
        byte[] sealedBytes;
        try
        {
            sealedBytes = Convert.FromBase64String(base64);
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
            using var aes = new AesGcm(key, TagBytes);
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
