using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Connectors.Persistence;

internal sealed class ConnectorRepository(UcpIntegratorDbContext db) : IConnectorRepository
{
    public Task<Connector?> GetAsync(CancellationToken cancellationToken) =>
        db.Connectors.Include(c => c.Versions).OrderBy(c => c.CreatedAt).FirstOrDefaultAsync(cancellationToken);

    public void Add(Connector connector) => db.Connectors.Add(connector);
}
