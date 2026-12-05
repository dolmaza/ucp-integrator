using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Abstractions.Agents;

public interface IAgentReadService
{
    Task<IReadOnlyList<AgentSummaryDto>> ListAsync(CancellationToken cancellationToken);

    Task<AgentDetailsDto?> GetAsync(AgentId id, CancellationToken cancellationToken);
}
