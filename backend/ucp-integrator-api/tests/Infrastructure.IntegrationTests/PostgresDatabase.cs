using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.ReadServices;

namespace UcpIntegrator.Infrastructure.IntegrationTests;

/// <summary>One migrated Postgres per test collection; each test resets the tables it uses.</summary>
public sealed class PostgresDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.1").Build();

    public NpgsqlDataSource DataSource { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        DapperConventions.Apply();
        DataSource = NpgsqlDataSource.Create(_postgres.GetConnectionString());
        await using var db = CreateDb();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await DataSource.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    internal UcpIntegratorDbContext CreateDb() => new(new DbContextOptionsBuilder<UcpIntegratorDbContext>()
        .UseNpgsql(_postgres.GetConnectionString())
        .UseSnakeCaseNamingConvention()
        .Options);

    public async Task ResetAsync()
    {
        await using var db = CreateDb();
        await db.Database.ExecuteSqlRawAsync("delete from outbox_messages; delete from orders; delete from connectors; delete from vault_secrets; delete from checkout_sessions; delete from cart_sessions; delete from agents; delete from signing_keys; delete from security_policies; delete from audit_entries; delete from audit_reveals; delete from upstream_call_stats;");
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresTestGroup : ICollectionFixture<PostgresDatabase>
{
    public const string Name = "Postgres";
}
