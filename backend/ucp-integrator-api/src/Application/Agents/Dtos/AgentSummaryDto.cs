using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Dtos;

public sealed record AgentSummaryDto(
    Guid Id,
    string Name,
    string ProfileUrl,
    AgentStatus Status,
    bool RegisteredByAdmin,
    int? RateLimitPerMinute,
    int ActiveApiKeys,
    DateTimeOffset CreatedAt,
    DateTimeOffset StatusChangedAt,
    DateTimeOffset? LastSeenAt,
    AgentAuthMethod? LastAuthMethod,
    int Revision);
