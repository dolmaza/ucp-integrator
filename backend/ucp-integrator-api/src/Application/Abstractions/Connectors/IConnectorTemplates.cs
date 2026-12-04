namespace UcpIntegrator.Application.Abstractions.Connectors;

/// <summary>Ready-made definitions a new connector can start from.</summary>
public interface IConnectorTemplates
{
    IReadOnlyList<ConnectorTemplate> List();

    ConnectorTemplate? Find(string key);
}
