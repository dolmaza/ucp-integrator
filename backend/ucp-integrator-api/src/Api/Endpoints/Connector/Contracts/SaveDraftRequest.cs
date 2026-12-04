using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Api.Endpoints.Connector.Contracts;

/// <param name="DefinitionRevision">The revision the editor loaded.</param>
public sealed record SaveDraftRequest(int DefinitionRevision, ConnectorDefinition Definition);
