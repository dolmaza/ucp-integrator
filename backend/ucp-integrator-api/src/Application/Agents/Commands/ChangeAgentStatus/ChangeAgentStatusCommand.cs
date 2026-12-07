using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Commands.ChangeAgentStatus;

/// <summary>Approves or denies an agent. Holding it for approval again is not a choice: deny it instead.</summary>
public sealed record ChangeAgentStatusCommand(Guid AgentId, AgentStatus Status) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("agent.status", AgentId, ("status", Status.ToString()));
}
