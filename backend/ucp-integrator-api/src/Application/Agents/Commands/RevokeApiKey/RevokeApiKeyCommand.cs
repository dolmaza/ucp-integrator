using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Agents.Commands.RevokeApiKey;

public sealed record RevokeApiKeyCommand(Guid AgentId, Guid KeyId) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("agent.api_key.revoke", AgentId, ("keyId", KeyId));
}
