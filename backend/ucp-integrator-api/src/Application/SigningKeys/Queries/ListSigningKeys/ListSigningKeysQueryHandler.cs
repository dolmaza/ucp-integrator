using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.SigningKeys.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.SigningKeys.Queries.ListSigningKeys;

internal sealed class ListSigningKeysQueryHandler(ISigningKeyReadService reads) : IQueryHandler<ListSigningKeysQuery, IReadOnlyList<SigningKeyDto>>
{
    public async Task<Result<IReadOnlyList<SigningKeyDto>>> HandleAsync(ListSigningKeysQuery query, CancellationToken cancellationToken) =>
        Result.Success(await reads.ListAsync(cancellationToken));
}
