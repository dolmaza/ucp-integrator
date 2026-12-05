namespace UcpIntegrator.Application.Abstractions.Messaging;

/// <summary>Work handed to the Worker through the outbox and the message bus.</summary>
public interface IIntegrationMessage
{
    /// <summary>The stable name the message travels under; never renamed once published.</summary>
    static abstract string MessageType { get; }
}
