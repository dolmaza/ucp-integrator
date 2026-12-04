namespace UcpIntegrator.Domain.Connectors;

/// <summary>The deployment is single-tenant: it fronts one store, so it holds at most one connector.</summary>
public interface IConnectorRepository
{
    Task<Connector?> GetAsync(CancellationToken cancellationToken);

    void Add(Connector connector);
}
