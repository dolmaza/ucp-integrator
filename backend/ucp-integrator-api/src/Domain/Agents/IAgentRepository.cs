namespace UcpIntegrator.Domain.Agents;

public interface IAgentRepository
{
    Task<Agent?> GetAsync(AgentId id, CancellationToken cancellationToken);

    Task<Agent?> FindByProfileUrlAsync(string profileUrl, CancellationToken cancellationToken);

    void Add(Agent agent);
}
