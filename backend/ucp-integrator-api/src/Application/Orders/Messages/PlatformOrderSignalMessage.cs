using UcpIntegrator.Application.Abstractions.Messaging;

namespace UcpIntegrator.Application.Orders.Messages;

/// <summary>The platform said an order changed (its webhook); the Worker reads the order back to see how.</summary>
public sealed record PlatformOrderSignalMessage(string PlatformOrderRef) : IIntegrationMessage
{
    public static string MessageType => "platform.order_signal";
}
