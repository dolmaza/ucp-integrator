namespace UcpIntegrator.Application.Abstractions.Linking;

/// <summary>
/// Seals personal data kept by identity linking (ADR-0007), and hashes low-entropy values (phones, one-time codes)
/// under a server key, so a copy of the database neither reveals nor lets anyone brute-force them.
/// </summary>
public interface ILinkingProtector
{
    string Seal(string plaintext, string purpose);

    /// <returns>Null when the value is not sealed by this key for this purpose.</returns>
    string? Open(string sealedText, string purpose);

    /// <summary>HMAC-SHA256 under a key derived for <paramref name="purpose"/>, hex: equal values hash equally.</summary>
    string KeyedHash(string value, string purpose);
}
