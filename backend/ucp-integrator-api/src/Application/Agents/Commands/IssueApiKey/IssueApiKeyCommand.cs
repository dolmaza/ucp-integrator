using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Agents.Commands.IssueApiKey;

public sealed record IssueApiKeyCommand(Guid AgentId, string? Label) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("agent.api_key.issue", AgentId, ("label", Label));
}
