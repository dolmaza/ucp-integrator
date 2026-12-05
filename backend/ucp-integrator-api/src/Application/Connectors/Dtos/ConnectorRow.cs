using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Connectors.Dtos;

public sealed record ConnectorRow(
    Guid Id,
    string Name,
    int Revision,
    int? ActiveVersionNumber,
    DateTimeOffset CreatedAt,
    IReadOnlyList<VersionSummaryDto> Versions,
    ConnectorDefinition? ActiveDefinition);
