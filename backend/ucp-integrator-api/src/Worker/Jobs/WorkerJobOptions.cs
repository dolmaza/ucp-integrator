namespace UcpIntegrator.Worker.Jobs;

public sealed class WorkerJobOptions
{
    public const string SectionName = "Worker";

    /// <summary>How often due webhook retries are looked for. Short: the first retry comes a second after a failure.</summary>
    public TimeSpan WebhookSweepInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How many due webhook events one sweep takes.</summary>
    public int WebhookSweepBatchSize { get; init; } = 20;

    /// <summary>How often the platform is polled for order changes, when the connector can be (the webhook fallback).</summary>
    public TimeSpan OrderPollInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How often pending orders past their timeout are looked for.</summary>
    public TimeSpan PendingOrderSweepInterval { get; init; } = TimeSpan.FromMinutes(1);
}
