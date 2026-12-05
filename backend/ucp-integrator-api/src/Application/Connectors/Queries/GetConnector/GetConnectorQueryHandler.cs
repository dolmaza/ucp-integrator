using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Connectors.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Application.Connectors.Queries.GetConnector;

internal sealed class GetConnectorQueryHandler(IConnectorReadService reads) : IQueryHandler<GetConnectorQuery, ConnectorDto>
{
    public async Task<Result<ConnectorDto>> HandleAsync(GetConnectorQuery query, CancellationToken cancellationToken) =>
        await reads.GetConnectorAsync(cancellationToken) is { } row
            ? new ConnectorDto(
                row.Id,
                row.Name,
                row.ActiveVersionNumber,
                row.Versions.FirstOrDefault(v => v.Status is ConnectorVersionStatus.Draft or ConnectorVersionStatus.Tested)?.Number,
                row.CreatedAt,
                row.Versions,
                row.ActiveDefinition?.DeriveManifest())
            : ConnectorErrors.NotFound;
}
