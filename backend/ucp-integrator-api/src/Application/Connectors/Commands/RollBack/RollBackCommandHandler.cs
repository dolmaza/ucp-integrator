using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Application.Connectors.Commands.RollBack;

internal sealed class RollBackCommandHandler(IConnectorRepository connectors, IUnitOfWork unitOfWork)
    : ICommandHandler<RollBackCommand>
{
    public async Task<Result> HandleAsync(RollBackCommand command, CancellationToken cancellationToken)
    {
        if (await connectors.GetAsync(cancellationToken) is not { } connector)
        {
            return Result.Failure(ConnectorErrors.NotFound);
        }

        var rolledBack = connector.RollBackTo(command.VersionNumber);
        return rolledBack.IsFailure
            ? rolledBack
            : await unitOfWork.SaveChangesAsync(ConnectorErrors.StaleRevision, cancellationToken);
    }
}
