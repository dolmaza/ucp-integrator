using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Application.Connectors.Dtos;

public sealed record VersionSummaryDto(
    int Number,
    ConnectorVersionStatus Status,
    bool IsActive,
    int? BasedOn,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? TestedAt,
    DateTimeOffset? PublishedAt);
