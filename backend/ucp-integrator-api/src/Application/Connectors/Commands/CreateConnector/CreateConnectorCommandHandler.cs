using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Application.Connectors.Dtos;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Connectors.Commands.CreateConnector;

internal sealed class CreateConnectorCommandHandler(
    IConnectorRepository connectors,
    IConnectorTemplates templates,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CreateConnectorCommand, ConnectorCreatedDto>
{
    public async Task<Result<ConnectorCreatedDto>> HandleAsync(CreateConnectorCommand command, CancellationToken cancellationToken)
    {
        if (await connectors.GetAsync(cancellationToken) is not null)
        {
            return ConnectorErrors.AlreadyExists;
        }

        var definition = ConnectorDefinition.Empty;
        if (command.TemplateKey is { } key)
        {
            if (templates.Find(key) is not { } template)
            {
                return ConnectorUseCaseErrors.TemplateNotFound;
            }

            definition = template.Definition;
        }

        var created = Connector.Create(command.Name, definition, clock.GetUtcNow());
        if (created.IsFailure)
        {
            return created.Error;
        }

        connectors.Add(created.Value);
        var saved = await unitOfWork.SaveChangesAsync(ConnectorErrors.AlreadyExists, cancellationToken);
        return saved.IsSuccess
            ? new ConnectorCreatedDto(created.Value.Id.Value, created.Value.OpenDraft!.Number)
            : saved.Error;
    }
}
