namespace UcpIntegrator.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string ConnectionString { get; init; } = "amqp://guest:guest@localhost:5672";

    /// <summary>The topic exchange integration messages are published to, routed by message type.</summary>
    public string Exchange { get; init; } = "ucp-integrator";

    /// <summary>The Worker's queue; a <c>.retry</c> queue beside it delays redeliveries, a <c>.parked</c> one keeps what failed for good.</summary>
    public string Queue { get; init; } = "ucp-integrator.worker";

    /// <summary>How long a message that failed waits before it is handled again.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How many times a message is handled before it is parked.</summary>
    public int MaxAttempts { get; init; } = 30;

    public ushort Prefetch { get; init; } = 16;

    /// <summary>How often the outbox is checked for messages to publish when it was last found empty.</summary>
    public TimeSpan OutboxPollInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    public int OutboxBatchSize { get; init; } = 100;

    public string RetryQueue => Queue + ".retry";

    public string ParkedQueue => Queue + ".parked";
}
