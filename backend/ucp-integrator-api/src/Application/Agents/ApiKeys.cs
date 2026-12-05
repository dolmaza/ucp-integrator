using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace UcpIntegrator.Application.Agents;

/// <summary>
/// The shape of agent API keys: <c>ucpk_{prefix}_{secret}</c>, a 12-character lookup prefix and 256 random bits.
/// Only the SHA-256 of the whole key is stored; a fast hash is enough for a secret with that much entropy.
/// </summary>
public static class ApiKeys
{
    public const string HeaderName = "X-API-Key";
    private const string Scheme = "ucpk";
    private const int PrefixLength = 12;
    private const string PrefixAlphabet = "abcdefghijklmnopqrstuvwxyz0123456789";

    public static (string Key, string Prefix, string Hash) Generate()
    {
        var prefix = RandomNumberGenerator.GetString(PrefixAlphabet, PrefixLength);
        var key = $"{Scheme}_{prefix}_{Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32))}";
        return (key, prefix, Hash(key));
    }

    /// <summary>Splits a presented key; false when it does not have the shape of one.</summary>
    public static bool TryParse(string? key, out string prefix, out string hash)
    {
        prefix = hash = string.Empty;
        if (key is null || key.Length is < 20 or > 100)
        {
            return false;
        }

        var parts = key.Split('_', 3);
        if (parts.Length != 3 || parts[0] != Scheme || parts[1].Length != PrefixLength || parts[1].Any(c => !PrefixAlphabet.Contains(c)))
        {
            return false;
        }

        prefix = parts[1];
        hash = Hash(key);
        return true;
    }

    private static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
