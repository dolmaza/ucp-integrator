using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Commands.ChangeAgentStatus;

internal sealed class ChangeAgentStatusCommandHandler(AgentChanges changes) : ICommandHandler<ChangeAgentStatusCommand, AgentDetailsDto>
{
    public Task<Result<AgentDetailsDto>> HandleAsync(ChangeAgentStatusCommand command, CancellationToken cancellationToken) =>
        changes.ApplyAsync(
            command.AgentId,
            (agent, now) => command.Status == AgentStatus.Allowed ? agent.Approve(now) : agent.Deny(now),
            cancellationToken);
}
