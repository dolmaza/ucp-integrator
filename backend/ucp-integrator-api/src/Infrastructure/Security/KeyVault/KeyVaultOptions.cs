namespace UcpIntegrator.Infrastructure.Security.KeyVault;

public sealed class KeyVaultOptions
{
    public const string SectionName = "KeyVault";

    /// <summary>Base64 of 32 random bytes (AES-256). Required outside Development; supply it from an env var or secret file.</summary>
    public string? MasterKey { get; init; }

    /// <summary>
    /// Master keys that were current before (security review M8). They open what they sealed and seal nothing. List one
    /// here while rotating, run the re-seal, then remove it. Empty entries are ignored, so a deployment can leave the
    /// setting in place with no value.
    /// </summary>
    public IReadOnlyList<string> PreviousMasterKeys { get; init; } = [];

    public IEnumerable<string> PreviousKeys() => PreviousMasterKeys.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim());
}
