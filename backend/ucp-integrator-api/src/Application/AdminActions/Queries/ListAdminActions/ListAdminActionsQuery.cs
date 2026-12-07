using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.AdminActions.Queries.ListAdminActions;

/// <summary>The admin action log, newest first. <paramref name="Before"/> is the last id of the previous page.</summary>
public sealed record ListAdminActionsQuery(Guid? Before, string? Action, int Limit);

internal sealed class ListAdminActionsQueryHandler(IAdminActionLog log) : IQueryHandler<ListAdminActionsQuery, IReadOnlyList<AdminActionDto>>
{
    public const int MaxLimit = 200;

    public async Task<Result<IReadOnlyList<AdminActionDto>>> HandleAsync(ListAdminActionsQuery query, CancellationToken cancellationToken) =>
        Result.Success(await log.ListAsync(query.Before, query.Action, Math.Clamp(query.Limit, 1, MaxLimit), cancellationToken));
}
