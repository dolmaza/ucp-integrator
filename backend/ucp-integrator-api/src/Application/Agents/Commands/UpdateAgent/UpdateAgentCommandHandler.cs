using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Commands.UpdateAgent;

internal sealed class UpdateAgentCommandHandler(AgentChanges changes) : ICommandHandler<UpdateAgentCommand, AgentDetailsDto>
{
    public Task<Result<AgentDetailsDto>> HandleAsync(UpdateAgentCommand command, CancellationToken cancellationToken) =>
        changes.ApplyAsync(
            command.AgentId,
            (agent, now) =>
            {
                if (agent.Revision != command.Revision)
                {
                    return Result.Failure(AgentErrors.ChangedConcurrently);
                }

                var renamed = agent.Rename(command.Name, now);
                return renamed.IsFailure ? renamed : agent.SetRateLimit(command.RateLimitPerMinute, now);
            },
            cancellationToken);
}
