using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Linking.Queries.ListIdentityLinks;

/// <summary>The most recent links, phones masked (ADR-0007).</summary>
internal sealed class ListIdentityLinksQueryHandler(IIdentityLinkReadService reads) : IQueryHandler<ListIdentityLinksQuery, IReadOnlyList<IdentityLinkDto>>
{
    private const int Limit = 500;

    public async Task<Result<IReadOnlyList<IdentityLinkDto>>> HandleAsync(ListIdentityLinksQuery query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<IdentityLinkDto>>([.. (await reads.ListLinksAsync(!query.IncludeRevoked, Limit, cancellationToken)).Select(IdentityLinkDto.From)]);
}
