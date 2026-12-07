using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Security.Commands.UpdateSecurityPolicy;

/// <param name="Revision">The revision the edit was based on; 0 to save for the first time.</param>
public sealed record UpdateSecurityPolicyCommand(
    int Revision, bool RequireSignedRequests, AgentStatus NewAgentStatus, int DefaultRateLimitPerMinute, int DataRetentionDays) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of(
            "security_policy.update", null, ("requireSignedRequests", RequireSignedRequests), ("newAgentStatus", NewAgentStatus.ToString()),
            ("defaultRateLimitPerMinute", DefaultRateLimitPerMinute), ("dataRetentionDays", DataRetentionDays));
}
