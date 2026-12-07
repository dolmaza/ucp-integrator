using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>One row of <c>admin_actions</c> (security review M7). EF owns the schema; a trigger refuses updates and deletes.</summary>
internal sealed class AdminActionRow
{
    public Guid Id { get; init; }

    public DateTimeOffset OccurredAt { get; init; }

    public Guid? AdminId { get; init; }

    public string? ClientAddress { get; init; }

    public string Action { get; init; } = string.Empty;

    public string? Target { get; init; }

    public string? Details { get; init; }

    public bool Succeeded { get; init; }

    public string? ErrorCode { get; init; }
}

/// <summary>
/// Writes on its own connection, outside the action's transaction: an action that failed and rolled back is still
/// in the log, as a failure.
/// </summary>
internal sealed class AdminActionLog(NpgsqlDataSource dataSource) : IAdminActionLog
{
    public async Task RecordAsync(AdminActionEntry entry, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            insert into admin_actions (id, occurred_at, admin_id, client_address, action, target, details, succeeded, error_code)
            values (@Id, @OccurredAt, @AdminId, @ClientAddress, @Action, @Target, @Details::jsonb, @Succeeded, @ErrorCode)
            """,
            new
            {
                Id = Guid.CreateVersion7(entry.OccurredAt),
                OccurredAt = entry.OccurredAt.ToUniversalTime(),
                entry.AdminId,
                ClientAddress = Cap(entry.ClientAddress, 64),
                Action = Cap(entry.Action, 64),
                Target = Cap(entry.Target, 512),
                Details = entry.DetailsJson,
                entry.Succeeded,
                ErrorCode = Cap(entry.ErrorCode, 128),
            },
            cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<AdminActionDto>> ListAsync(Guid? before, string? action, int limit, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<AdminActionDto>(new CommandDefinition(
            """
            select a.id as Id, a.occurred_at as OccurredAt, a.admin_id as AdminId, u.email as AdminEmail, a.client_address as ClientAddress,
                   a.action as Action, a.target as Target, a.details::text as Details, a.succeeded as Succeeded, a.error_code as ErrorCode
            from admin_actions a
            left join admin_users u on u.id = a.admin_id
            where (@before::uuid is null or a.id < @before) and (@action::text is null or a.action = @action)
            order by a.id desc
            limit @limit
            """,
            new { before, action, limit },
            cancellationToken: cancellationToken));
        return rows.AsList();
    }

    private static string? Cap(string? value, int length) => value is not null && value.Length > length ? value[..length] : value;
}
