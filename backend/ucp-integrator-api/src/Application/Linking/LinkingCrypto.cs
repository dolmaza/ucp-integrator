using System.Security.Cryptography;
using System.Text;

namespace UcpIntegrator.Application.Linking;

/// <summary>Random secrets, their hashes and the PKCE check of identity linking.</summary>
public static class LinkingCrypto
{
    public const string AccessTokenPrefix = "ucpat_";
    public const string RefreshTokenPrefix = "ucprt_";
    public const string AuthorizationCodePrefix = "ucpac_";
    public const string ClientSecretPrefix = "ucpcs_";

    /// <summary>256 random bits, base64url, behind a prefix that says what the secret is.</summary>
    public static string NewSecret(string prefix) => prefix + Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>SHA-256, hex. Enough for random secrets; low-entropy values use a keyed hash instead.</summary>
    public static string Sha256Hex(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string NewOtp(int length) =>
        RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, length)).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(length, '0');

    /// <summary>An S256 challenge: base64url of a SHA-256, 43 characters.</summary>
    public static bool IsValidChallenge(string? challenge) =>
        challenge is { Length: 43 } && challenge.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>RFC 7636 §4.6 with S256; verifiers are 43 to 128 unreserved characters.</summary>
    public static bool VerifyPkce(string? verifier, string challenge)
    {
        if (verifier is not { Length: >= 43 and <= 128 } || !verifier.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~'))
        {
            return false;
        }

        var computed = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(challenge));
    }

    public static bool FixedTimeEquals(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
