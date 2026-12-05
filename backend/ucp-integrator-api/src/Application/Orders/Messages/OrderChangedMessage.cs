using UcpIntegrator.Application.Abstractions.Messaging;

namespace UcpIntegrator.Application.Orders.Messages;

/// <summary>
/// An agent's order was created or changed: its platform must hear of it by webhook. <paramref name="Revision"/> names
/// the change, so a message seen twice still makes one event.
/// </summary>
public sealed record OrderChangedMessage(Guid OrderId, int Revision) : IIntegrationMessage
{
    public static string MessageType => "order.changed";
}
