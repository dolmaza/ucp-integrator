using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Security;

[Collection(PostgresTestGroup.Name)]
public sealed class RetentionPurgeTests(PostgresDatabase database) : IAsyncLifetime
{
    public Task InitializeAsync() => database.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Purge_RemovesOnlyEndedSessionsPastRetention()
    {
        var now = DateTimeOffset.UtcNow;
        await using (var connection = await database.DataSource.OpenConnectionAsync())
        {
            const string insert = """
                insert into checkout_sessions (id, platform_cart_ref, currency, agent_profile_url, status, fulfillment_method, shipping_destination_id,
                                               revision, created_at, updated_at, expires_at)
                values (@id, 'cart', 'GEL', 'https://a.example/ucp', @status, 'Shipping', 'dest_1', 1, @at, @at, @expires)
                """;
            await connection.ExecuteAsync(insert, new { id = "chk_old_done", status = "Completed", at = now.AddDays(-100), expires = now.AddDays(-99) });
            await connection.ExecuteAsync(insert, new { id = "chk_old_open", status = "Incomplete", at = now.AddDays(-100), expires = now.AddDays(-99) });
            await connection.ExecuteAsync(insert, new { id = "chk_recent", status = "Canceled", at = now.AddDays(-5), expires = now.AddDays(-4) });
        }

        var purge = new RetentionPurgeService(
            database.DataSource, new FixedPolicy(), Options.Create(new RetentionOptions()), TimeProvider.System, NullLogger<RetentionPurgeService>.Instance);

        (await purge.PurgeAsync(CancellationToken.None)).Should().Be(2);

        await using var check = await database.DataSource.OpenConnectionAsync();
        (await check.QueryAsync<string>("select id from checkout_sessions")).Should().Equal("chk_recent");
    }

    private sealed class FixedPolicy : ISecurityPolicySource
    {
        public Task<SecurityPolicySnapshot> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new SecurityPolicySnapshot(true, AgentStatus.PendingApproval, 120, 90));

        public void Invalidate()
        {
        }
    }
}
