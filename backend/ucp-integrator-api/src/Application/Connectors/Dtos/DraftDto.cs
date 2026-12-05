using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Application.Connectors.Dtos;

public sealed record DraftDto(int Number, int DefinitionRevision, ConnectorVersionStatus Status);
