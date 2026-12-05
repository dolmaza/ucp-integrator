namespace UcpIntegrator.Infrastructure.Security.Pii;

public sealed class RetentionOptions
{
    public const string SectionName = "Retention";

    /// <summary>How often the purge runs. The retention period itself is in the security policy.</summary>
    public TimeSpan PurgeInterval { get; init; } = TimeSpan.FromHours(1);
}
