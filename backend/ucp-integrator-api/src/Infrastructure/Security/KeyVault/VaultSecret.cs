namespace UcpIntegrator.Infrastructure.Security.KeyVault;

/// <summary>An AES-256-GCM sealed secret; the name is bound in as associated data, so a ciphertext can't be moved to another name.</summary>
internal sealed class VaultSecret
{
    public required string Name { get; init; }

    public required byte[] Nonce { get; set; }

    public required byte[] Ciphertext { get; set; }

    public required byte[] Tag { get; set; }

    /// <summary>The id of the master key that sealed it; null for a secret stored before ids were written.</summary>
    public string? KeyId { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The hosts a connector may send the secret to; empty when no connector may use it.</summary>
    public List<string> AllowedHosts { get; set; } = [];
}
