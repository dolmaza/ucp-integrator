using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Connectors.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Connectors.Queries.ListConnectorTemplates;

internal sealed class ListConnectorTemplatesQueryHandler(IConnectorTemplates templates)
    : IQueryHandler<ListConnectorTemplatesQuery, IReadOnlyList<ConnectorTemplateDto>>
{
    public Task<Result<IReadOnlyList<ConnectorTemplateDto>>> HandleAsync(ListConnectorTemplatesQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success<IReadOnlyList<ConnectorTemplateDto>>(
            [.. templates.List().Select(t => new ConnectorTemplateDto(t.Key, t.Name, t.Description))]));
}
