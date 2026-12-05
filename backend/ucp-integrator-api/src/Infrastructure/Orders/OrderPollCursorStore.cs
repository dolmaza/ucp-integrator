using Dapper;
using Npgsql;
using UcpIntegrator.Application.Orders;

namespace UcpIntegrator.Infrastructure.Orders;

internal sealed class OrderPollCursorStore(NpgsqlDataSource dataSource, TimeProvider clock) : IOrderPollCursorStore
{
    public async Task<string?> GetAsync(int connectorVersion, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<string?>(new CommandDefinition(
            "select cursor from order_poll_cursors where connector_version = @connectorVersion", new { connectorVersion }, cancellationToken: cancellationToken));
    }

    public async Task SetAsync(int connectorVersion, string? cursor, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            insert into order_poll_cursors (connector_version, cursor, updated_at) values (@connectorVersion, @cursor, @now)
            on conflict (connector_version) do update set cursor = excluded.cursor, updated_at = excluded.updated_at
            """,
            new { connectorVersion, cursor, now = clock.GetUtcNow() },
            cancellationToken: cancellationToken));
    }
}
