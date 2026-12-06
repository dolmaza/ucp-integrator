namespace UcpIntegrator.Domain.Agents;

public interface IAgentRepository
{
    Task<Agent?> GetAsync(AgentId id, CancellationToken cancellationToken);

    Task<Agent?> FindByProfileUrlAsync(string profileUrl, CancellationToken cancellationToken);

    /// <summary>How many agents under <paramref name="origin"/> (scheme and authority) enrolled themselves by calling.</summary>
    Task<int> CountDiscoveredAtOriginAsync(string origin, CancellationToken cancellationToken);

    void Add(Agent agent);
}
