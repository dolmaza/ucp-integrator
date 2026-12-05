using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Linking.Queries.ListOAuthClients;

internal sealed class ListOAuthClientsQueryHandler(IIdentityLinkReadService reads) : IQueryHandler<ListOAuthClientsQuery, IReadOnlyList<OAuthClientDto>>
{
    public async Task<Result<IReadOnlyList<OAuthClientDto>>> HandleAsync(ListOAuthClientsQuery query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<OAuthClientDto>>([.. (await reads.ListClientsAsync(cancellationToken)).Select(OAuthClientDto.From)]);
}
