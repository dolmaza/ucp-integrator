using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Agents.Commands.RevokeApiKey;

internal sealed class RevokeApiKeyCommandHandler(AgentChanges changes) : ICommandHandler<RevokeApiKeyCommand, AgentDetailsDto>
{
    public Task<Result<AgentDetailsDto>> HandleAsync(RevokeApiKeyCommand command, CancellationToken cancellationToken) =>
        changes.ApplyAsync(command.AgentId, (agent, now) => agent.RevokeApiKey(command.KeyId, now), cancellationToken);
}
