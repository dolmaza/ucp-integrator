using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Abstractions.Agents;

/// <summary>The registry as UCP requests see it: fast, briefly cached lookups and a throttled last-seen stamp.</summary>
public interface IAgentDirectory
{
    Task<AgentAccess?> FindByProfileUrlAsync(string profileUrl, CancellationToken cancellationToken);

    /// <summary>The agent holding an active key with this prefix and SHA-256 hash.</summary>
    Task<AgentAccess?> FindByApiKeyAsync(string prefix, string hash, CancellationToken cancellationToken);

    /// <summary>Notes that the agent called, at most about once a minute per agent.</summary>
    Task RecordSeenAsync(AgentId agent, AgentAuthMethod method, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Drops cached entries after an admin change, so it applies on this instance at once.</summary>
    void Invalidate();
}
