using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Application.Connectors.Commands.DiscardDraft;

internal sealed class DiscardDraftCommandHandler(IConnectorRepository connectors, IUnitOfWork unitOfWork)
    : ICommandHandler<DiscardDraftCommand>
{
    public async Task<Result> HandleAsync(DiscardDraftCommand command, CancellationToken cancellationToken)
    {
        if (await connectors.GetAsync(cancellationToken) is not { } connector)
        {
            return Result.Failure(ConnectorErrors.NotFound);
        }

        var discarded = connector.DiscardDraft(command.VersionNumber);
        return discarded.IsFailure
            ? discarded
            : await unitOfWork.SaveChangesAsync(ConnectorErrors.StaleRevision, cancellationToken);
    }
}
