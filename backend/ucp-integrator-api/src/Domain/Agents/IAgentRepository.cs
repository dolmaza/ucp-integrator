namespace UcpIntegrator.Domain.Agents;

public interface IAgentRepository
{
    Task<Agent?> GetAsync(AgentId id, CancellationToken cancellationToken);

    Task<Agent?> FindByProfileUrlAsync(string profileUrl, CancellationToken cancellationToken);

    /// <summary>How many agents under <paramref name="origin"/> (scheme and authority) enrolled themselves by calling.</summary>
    Task<int> CountDiscoveredAtOriginAsync(string origin, CancellationToken cancellationToken);

    /// <summary>
    /// Makes this unit of work the only one enrolling agents from <paramref name="origin"/> until it is saved, so the
    /// count and the enrolment that follows it cannot be passed by two requests together.
    /// </summary>
    Task LockOriginAsync(string origin, CancellationToken cancellationToken);

    void Add(Agent agent);
}
