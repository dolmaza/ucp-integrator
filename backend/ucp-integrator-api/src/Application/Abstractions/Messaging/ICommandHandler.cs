using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Messaging;

public interface ICommandHandler<in TCommand>
{
    Task<Result> HandleAsync(TCommand command, CancellationToken cancellationToken);
}
