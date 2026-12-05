using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Abstractions.Agents;

/// <summary>What a UCP request needs to know about the calling agent, read on every request.</summary>
public sealed record AgentAccess(AgentId Id, string ProfileUrl, AgentStatus Status, int? RateLimitPerMinute);
