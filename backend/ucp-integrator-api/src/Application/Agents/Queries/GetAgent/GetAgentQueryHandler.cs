using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Queries.GetAgent;

internal sealed class GetAgentQueryHandler(IAgentReadService reads) : IQueryHandler<GetAgentQuery, AgentDetailsDto>
{
    public async Task<Result<AgentDetailsDto>> HandleAsync(GetAgentQuery query, CancellationToken cancellationToken) =>
        await reads.GetAsync(new AgentId(query.AgentId), cancellationToken) is { } agent ? agent : AgentErrors.NotFound;
}
