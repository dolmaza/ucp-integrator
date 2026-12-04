using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Connectors.Dtos;

public sealed record VersionRow(VersionSummaryDto Summary, int DefinitionRevision, ConnectorDefinition Definition);
