namespace UcpIntegrator.Api.Endpoints.Connector.Contracts;

public sealed record CreateConnectorRequest(string Name, string? TemplateKey);
