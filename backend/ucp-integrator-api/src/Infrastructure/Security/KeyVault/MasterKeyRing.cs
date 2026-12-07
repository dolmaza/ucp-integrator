using System.Security.Cryptography;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace UcpIntegrator.Infrastructure.Security.KeyVault;

/// <summary>One master key and the short id written beside what it seals.</summary>
internal sealed record MasterKey(string Id, byte[] Bytes);

/// <summary>
/// The master keys this process holds (security review M8): the current one, which seals, and the previous ones,
/// which only open what they sealed until it has been sealed again. A key's id is derived from the key, so no
/// deployment has to invent or remember one.
/// </summary>
internal sealed class MasterKeyRing
{
    /// <summary>Development only, so local secrets survive restarts. Never valid outside Development.</summary>
    private const string DevelopmentMasterKey = "dWNwLWludGVncmF0b3ItZGV2LW9ubHktbWFzdGVyLWs=";

    public MasterKeyRing(IOptions<KeyVaultOptions> options, IHostEnvironment environment)
    {
        var current = options.Value.MasterKey ?? (environment.IsDevelopment()
            ? DevelopmentMasterKey
            : throw new InvalidOperationException($"{KeyVaultOptions.SectionName}:{nameof(KeyVaultOptions.MasterKey)} must be configured."));
        Current = Of(current);
        Previous = [.. options.Value.PreviousKeys().Select(Of).Where(k => k.Id != Current.Id).DistinctBy(k => k.Id)];
        All = [Current, .. Previous];
    }

    public MasterKey Current { get; }

    public IReadOnlyList<MasterKey> Previous { get; }

    /// <summary>The current key first: the order in which a value with no key id is tried.</summary>
    public IReadOnlyList<MasterKey> All { get; }

    public MasterKey? Find(string id) => All.FirstOrDefault(k => string.Equals(k.Id, id, StringComparison.Ordinal));

    public static bool IsValid(string? value)
    {
        Span<byte> buffer = stackalloc byte[64];
        return Convert.TryFromBase64String(value ?? string.Empty, buffer, out var written) && written == 32;
    }

    /// <summary>Eight hex characters of a hash of the key: enough to tell keys apart, nothing that helps guess one.</summary>
    private static MasterKey Of(string base64)
    {
        var bytes = Convert.FromBase64String(base64);
        var digest = HKDF.DeriveKey(HashAlgorithmName.SHA256, bytes, 4, salt: [], info: "ucp-integrator/master-key-id/v1"u8.ToArray());
        return new MasterKey(Convert.ToHexStringLower(digest), bytes);
    }
}
