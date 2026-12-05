using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Api.Endpoints.Security.Contracts;

public sealed record UpdateSecurityPolicyRequest(
    int Revision, bool RequireSignedRequests, AgentStatus NewAgentStatus, int DefaultRateLimitPerMinute, int DataRetentionDays);
