using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents;

/// <summary>Loads an agent, applies an admin's change, saves it, and makes UCP requests see it at once.</summary>
internal sealed class AgentChanges(IAgentRepository agents, IUnitOfWork unitOfWork, IAgentDirectory directory, IAgentReadService reads, TimeProvider clock)
{
    public async Task<Result<AgentDetailsDto>> ApplyAsync(Guid id, Func<Agent, DateTimeOffset, Result> change, CancellationToken cancellationToken)
    {
        if (await agents.GetAsync(new AgentId(id), cancellationToken) is not { } agent)
        {
            return AgentErrors.NotFound;
        }

        var changed = change(agent, clock.GetUtcNow());
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        return await SaveAsync(agent.Id, cancellationToken);
    }

    public async Task<Result<AgentDetailsDto>> SaveAsync(AgentId id, CancellationToken cancellationToken)
    {
        var saved = await unitOfWork.SaveChangesAsync(AgentErrors.ChangedConcurrently, cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        directory.Invalidate();
        return await reads.GetAsync(id, cancellationToken) is { } details ? details : AgentErrors.NotFound;
    }
}
