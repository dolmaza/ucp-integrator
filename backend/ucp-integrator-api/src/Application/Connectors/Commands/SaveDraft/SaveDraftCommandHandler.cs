using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Application.Connectors.Dtos;

namespace UcpIntegrator.Application.Connectors.Commands.SaveDraft;

internal sealed class SaveDraftCommandHandler(IConnectorRepository connectors, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<SaveDraftCommand, DraftDto>
{
    public async Task<Result<DraftDto>> HandleAsync(SaveDraftCommand command, CancellationToken cancellationToken)
    {
        if (await connectors.GetAsync(cancellationToken) is not { } connector)
        {
            return ConnectorErrors.NotFound;
        }

        if (connector.Find(command.VersionNumber) is { } current && current.DefinitionRevision != command.ExpectedDefinitionRevision)
        {
            return ConnectorErrors.StaleRevision;
        }

        var updated = connector.UpdateDraft(command.VersionNumber, command.Definition, clock.GetUtcNow());
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(ConnectorErrors.StaleRevision, cancellationToken);
        var draft = connector.Find(command.VersionNumber)!;
        return saved.IsSuccess ? new DraftDto(draft.Number, draft.DefinitionRevision, draft.Status) : saved.Error;
    }
}
