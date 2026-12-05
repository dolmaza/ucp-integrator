namespace UcpIntegrator.Application.Webhooks;

public sealed class WebhookOptions
{
    public const string SectionName = "Webhooks";

    /// <summary>How long an attempt holds its delivery from other workers; longer than <see cref="Timeout"/>.</summary>
    public TimeSpan AttemptLease { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How long one attempt waits for the endpoint to answer.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);
}
