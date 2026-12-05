namespace UcpIntegrator.Application.Abstractions.Messaging;

/// <summary>
/// Handles one integration message in the Worker. Delivery is at least once, so a handler must cope with seeing the
/// same message again.
/// </summary>
public interface IMessageHandler<in TMessage>
    where TMessage : IIntegrationMessage
{
    Task HandleAsync(TMessage message, CancellationToken cancellationToken);
}
