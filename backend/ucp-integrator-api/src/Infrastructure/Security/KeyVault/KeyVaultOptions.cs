namespace UcpIntegrator.Infrastructure.Security.KeyVault;

public sealed class KeyVaultOptions
{
    public const string SectionName = "KeyVault";

    /// <summary>Base64 of 32 random bytes (AES-256). Required outside Development; supply it from an env var or secret file.</summary>
    public string? MasterKey { get; init; }
}
