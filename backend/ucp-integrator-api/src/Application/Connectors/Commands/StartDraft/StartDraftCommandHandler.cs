using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Application.Connectors.Dtos;

namespace UcpIntegrator.Application.Connectors.Commands.StartDraft;

internal sealed class StartDraftCommandHandler(IConnectorRepository connectors, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<StartDraftCommand, DraftDto>
{
    public async Task<Result<DraftDto>> HandleAsync(StartDraftCommand command, CancellationToken cancellationToken)
    {
        if (await connectors.GetAsync(cancellationToken) is not { } connector)
        {
            return ConnectorErrors.NotFound;
        }

        var draft = connector.StartDraft(command.FromVersion, clock.GetUtcNow());
        if (draft.IsFailure)
        {
            return draft.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(ConnectorErrors.DraftAlreadyOpen, cancellationToken);
        return saved.IsSuccess
            ? new DraftDto(draft.Value.Number, draft.Value.DefinitionRevision, draft.Value.Status)
            : saved.Error;
    }
}
