using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Agents;

internal sealed class AgentRepository(UcpIntegratorDbContext db) : IAgentRepository
{
    public Task<Agent?> GetAsync(AgentId id, CancellationToken cancellationToken) =>
        db.Agents.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<Agent?> FindByProfileUrlAsync(string profileUrl, CancellationToken cancellationToken) =>
        db.Agents.SingleOrDefaultAsync(a => a.ProfileUrl == profileUrl, cancellationToken);

    public Task<int> CountDiscoveredAtOriginAsync(string origin, CancellationToken cancellationToken)
    {
        var prefix = origin.TrimEnd('/') + "/";
        return db.Agents.CountAsync(a => !a.RegisteredByAdmin && a.ProfileUrl.StartsWith(prefix), cancellationToken);
    }

    public void Add(Agent agent) => db.Agents.Add(agent);
}
