namespace UcpIntegrator.Api.Endpoints.Agents.Contracts;

/// <param name="RateLimitPerMinute">Null follows the security policy's default.</param>
public sealed record UpdateAgentRequest(int Revision, string? Name, int? RateLimitPerMinute);
