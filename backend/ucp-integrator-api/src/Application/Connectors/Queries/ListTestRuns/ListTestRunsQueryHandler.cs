using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Connectors.Queries.ListTestRuns;

internal sealed class ListTestRunsQueryHandler(IConnectorReadService reads) : IQueryHandler<ListTestRunsQuery, IReadOnlyList<TestRun>>
{
    private const int MaxLimit = 50;

    public async Task<Result<IReadOnlyList<TestRun>>> HandleAsync(ListTestRunsQuery query, CancellationToken cancellationToken) =>
        Result.Success(await reads.ListTestRunsAsync(
            query.VersionNumber, query.OperationKey, Math.Clamp(query.Limit, 1, MaxLimit), cancellationToken));
}
