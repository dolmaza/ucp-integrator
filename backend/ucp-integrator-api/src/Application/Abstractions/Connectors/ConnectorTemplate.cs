using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Abstractions.Connectors;

public sealed record ConnectorTemplate(string Key, string Name, string Description, ConnectorDefinition Definition);
