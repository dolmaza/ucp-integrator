namespace UcpIntegrator.Application.Agents.Commands.UpdateAgent;

/// <param name="RateLimitPerMinute">Null follows the security policy's default.</param>
public sealed record UpdateAgentCommand(Guid AgentId, int Revision, string? Name, int? RateLimitPerMinute);
