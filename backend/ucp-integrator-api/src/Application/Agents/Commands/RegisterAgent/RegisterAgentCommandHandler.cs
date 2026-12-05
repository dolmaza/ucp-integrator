using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Commands.RegisterAgent;

internal sealed class RegisterAgentCommandHandler(IAgentRepository agents, AgentChanges changes, IOptions<UcpOptions> options, TimeProvider clock)
    : ICommandHandler<RegisterAgentCommand, AgentDetailsDto>
{
    public async Task<Result<AgentDetailsDto>> HandleAsync(RegisterAgentCommand command, CancellationToken cancellationToken)
    {
        var url = Agent.NormalizeProfileUrl(command.ProfileUrl, options.Value.AllowInsecureProfileUrls);
        if (url.IsFailure)
        {
            return url.Error;
        }

        if (await agents.FindByProfileUrlAsync(url.Value, cancellationToken) is not null)
        {
            return AgentErrors.AlreadyRegistered;
        }

        var registered = Agent.Register(url.Value, command.Name, clock.GetUtcNow());
        if (registered.IsFailure)
        {
            return registered.Error;
        }

        agents.Add(registered.Value);
        var saved = await changes.SaveAsync(registered.Value.Id, cancellationToken);
        return saved.IsFailure && saved.Error == AgentErrors.ChangedConcurrently ? AgentErrors.AlreadyRegistered : saved;
    }
}
