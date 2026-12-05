using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Abstractions.Agents;

/// <summary>
/// A token bucket per agent, shared by every instance of the gateway. It fails open: when its store is unreachable,
/// requests are admitted, since refusing every agent would be the larger harm.
/// </summary>
public interface IAgentRateLimiter
{
    Task<RateLimitDecision> AcquireAsync(AgentId agent, int perMinute, CancellationToken cancellationToken);
}
