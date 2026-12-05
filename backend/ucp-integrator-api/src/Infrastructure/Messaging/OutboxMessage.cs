namespace UcpIntegrator.Infrastructure.Messaging;

/// <summary>A row of <c>outbox_messages</c>: written with the change that caused it, published after it commits.</summary>
internal sealed class OutboxMessage
{
    public long Id { get; init; }

    public required Guid MessageId { get; init; }

    public required string Type { get; init; }

    public required string Payload { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? PublishedAt { get; set; }
}
