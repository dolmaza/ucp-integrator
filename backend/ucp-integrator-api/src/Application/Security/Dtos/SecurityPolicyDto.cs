using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Security;

namespace UcpIntegrator.Application.Security.Dtos;

/// <param name="Revision">0 until first saved.</param>
public sealed record SecurityPolicyDto(
    bool RequireSignedRequests, AgentStatus NewAgentStatus, int DefaultRateLimitPerMinute, int DataRetentionDays, int Revision, DateTimeOffset? UpdatedAt)
{
    public static SecurityPolicyDto From(SecurityPolicy policy, bool saved) => new(
        policy.RequireSignedRequests,
        policy.NewAgentStatus,
        policy.DefaultRateLimitPerMinute,
        policy.DataRetentionDays,
        saved ? policy.Revision : 0,
        saved ? policy.UpdatedAt : null);
}
