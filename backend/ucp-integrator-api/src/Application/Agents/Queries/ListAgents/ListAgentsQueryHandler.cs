using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Agents.Queries.ListAgents;

internal sealed class ListAgentsQueryHandler(IAgentReadService reads) : IQueryHandler<ListAgentsQuery, IReadOnlyList<AgentSummaryDto>>
{
    public async Task<Result<IReadOnlyList<AgentSummaryDto>>> HandleAsync(ListAgentsQuery query, CancellationToken cancellationToken) =>
        Result.Success(await reads.ListAsync(cancellationToken));
}
