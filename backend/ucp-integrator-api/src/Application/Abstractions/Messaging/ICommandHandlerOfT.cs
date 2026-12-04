using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Messaging;

public interface ICommandHandler<in TCommand, TResponse>
{
    Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken);
}
