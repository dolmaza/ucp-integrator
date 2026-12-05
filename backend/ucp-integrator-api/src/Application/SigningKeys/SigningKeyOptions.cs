namespace UcpIntegrator.Application.SigningKeys;

public sealed class SigningKeyOptions
{
    public const string SectionName = "SigningKeys";

    /// <summary>How long a rotated-out key stays published; signatures.md, Key Rotation asks for at least 7 days.</summary>
    public TimeSpan RetiredKeyGrace { get; init; } = TimeSpan.FromDays(7);
}
