namespace UcpIntegrator.Application.Abstractions.Messaging;

/// <summary>
/// The transactional outbox: a message enqueued here is stored with the unit of work's changes and published to the
/// message bus only once they are committed, so neither happens without the other.
/// </summary>
public interface IOutbox
{
    void Enqueue<TMessage>(TMessage message)
        where TMessage : IIntegrationMessage;
}
