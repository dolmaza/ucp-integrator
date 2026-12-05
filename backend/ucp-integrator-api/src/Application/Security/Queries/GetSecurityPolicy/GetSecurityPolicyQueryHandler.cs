using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Security.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Security;

namespace UcpIntegrator.Application.Security.Queries.GetSecurityPolicy;

internal sealed class GetSecurityPolicyQueryHandler(ISecurityPolicyRepository repository) : IQueryHandler<GetSecurityPolicyQuery, SecurityPolicyDto>
{
    public async Task<Result<SecurityPolicyDto>> HandleAsync(GetSecurityPolicyQuery query, CancellationToken cancellationToken) =>
        await repository.GetAsync(cancellationToken) is { } saved
            ? SecurityPolicyDto.From(saved, saved: true)
            : SecurityPolicyDto.From(SecurityPolicy.Defaults(), saved: false);
}
