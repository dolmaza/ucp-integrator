using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Connectors.Commands.CreateConnector;

/// <param name="TemplateKey">A template to start from; without one the first draft is empty.</param>
public sealed record CreateConnectorCommand(string Name, string? TemplateKey) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("connector.create", Name, ("template", TemplateKey));
}
