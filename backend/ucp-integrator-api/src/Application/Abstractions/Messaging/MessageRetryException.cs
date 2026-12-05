using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Messaging;

/// <summary>
/// A message could not be handled now but may succeed later (the platform or an agent unreachable): the bus redelivers
/// it after a pause instead of dropping it.
/// </summary>
public sealed class MessageRetryException(Error error) : Exception(error.Message)
{
    public Error Error { get; } = error;
}
