using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Security;

namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>The security policy as UCP requests read it, on every call.</summary>
public sealed record SecurityPolicySnapshot(bool RequireSignedRequests, AgentStatus NewAgentStatus, int DefaultRateLimitPerMinute, int DataRetentionDays)
{
    public static SecurityPolicySnapshot From(SecurityPolicy policy) =>
        new(policy.RequireSignedRequests, policy.NewAgentStatus, policy.DefaultRateLimitPerMinute, policy.DataRetentionDays);
}
