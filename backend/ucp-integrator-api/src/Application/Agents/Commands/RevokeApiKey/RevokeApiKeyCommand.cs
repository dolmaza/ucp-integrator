namespace UcpIntegrator.Application.Agents.Commands.RevokeApiKey;

public sealed record RevokeApiKeyCommand(Guid AgentId, Guid KeyId);
