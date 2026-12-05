using UcpIntegrator.Domain.Connectors.Manifest;

namespace UcpIntegrator.Application.Connectors.Dtos;

public sealed record ConnectorDto(
    Guid Id,
    string Name,
    int? ActiveVersion,
    int? OpenDraftVersion,
    DateTimeOffset CreatedAt,
    IReadOnlyList<VersionSummaryDto> Versions,
    ConnectorManifest? ActiveManifest);
