using System.Security.Cryptography;
using UcpIntegrator.Application.Ucp.Http;

namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>
/// RFC 9530 <c>Content-Digest</c> over the raw body bytes, never a re-serialized JSON (signatures.md, REST Request
/// Signing). Only <c>sha-256</c> is required and only it is checked.
/// </summary>
public static class ContentDigest
{
    public const string HeaderName = "Content-Digest";
    private const string Algorithm = "sha-256";

    public static string Compute(ReadOnlySpan<byte> body) => $"{Algorithm}=:{Convert.ToBase64String(SHA256.HashData(body))}:";

    /// <summary>The header names a <c>sha-256</c> digest equal to the body's.</summary>
    public static bool Matches(string? header, ReadOnlySpan<byte> body)
    {
        if (!StructuredFields.TryParseDictionary(header, out var members)
            || !members.TryGetValue(Algorithm, out var digest) || digest.Value is not byte[] expected)
        {
            return false;
        }

        Span<byte> actual = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(body, actual);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
