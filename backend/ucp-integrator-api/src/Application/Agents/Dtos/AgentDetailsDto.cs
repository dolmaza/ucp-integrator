namespace UcpIntegrator.Application.Agents.Dtos;

public sealed record AgentDetailsDto(AgentSummaryDto Agent, IReadOnlyList<ApiKeyDto> ApiKeys);
