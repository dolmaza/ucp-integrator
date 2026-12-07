using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Security;

/// <summary>
/// Upgrading a gateway that already has secrets: one a live connector uses stays usable, bound to the hosts (and explicit
/// ports) its connectors call; every other secret is bound to no host.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class SecretAllowedHostsMigrationTests(PostgresDatabase database)
{
    [Fact]
    public async Task Up_BindsTheLiveConnectorsSecretToItsHosts_AndNoOtherSecret()
    {
        await database.ResetAsync();
        await using var db = database.CreateDb();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("Phase10MonitoringAudit");
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                insert into connectors (id, name, revision, active_version_number, created_at)
                values ('11111111-1111-1111-1111-111111111111', 'Shop', 1, 2, now()),
                       ('11111111-1111-1111-1111-111111111112', 'Second shop', 1, 1, now());
                insert into connector_versions (id, connector_id, number, status, definition, definition_revision, created_at, updated_at)
                values
                    ('22222222-2222-2222-2222-222222222221', '11111111-1111-1111-1111-111111111111', 1, 'archived',
                     '{{"baseUrl":"https://old.example/api","auth":{{"scheme":"apiKey","secretRef":"old-key"}}}}', 1, now(), now()),
                    ('22222222-2222-2222-2222-222222222222', '11111111-1111-1111-1111-111111111111', 2, 'published',
                     '{{"baseUrl":"https://Shop.Example:8443/wp-json","allowedUrls":["https://auth.example/oauth"],"auth":{{"scheme":"hmac","secretRef":"shop-key"}}}}', 1, now(), now()),
                    ('22222222-2222-2222-2222-222222222224', '11111111-1111-1111-1111-111111111112', 1, 'published',
                     '{{"baseUrl":"https://[2001:DB8::1]:9443/api","allowedUrls":["https://second.example"],"auth":{{"scheme":"apiKey","secretRef":"shop-key"}}}}', 1, now(), now()),
                    ('22222222-2222-2222-2222-222222222223', '11111111-1111-1111-1111-111111111111', 3, 'draft',
                     '{{"baseUrl":"https://draft.example","auth":{{"scheme":"apiKey","secretRef":"brevo-api-key"}}}}', 1, now(), now());
                insert into vault_secrets (name, nonce, ciphertext, tag, updated_at)
                values ('shop-key', '\\x00', '\\x00', '\\x00', now()), ('old-key', '\\x00', '\\x00', '\\x00', now()), ('brevo-api-key', '\\x00', '\\x00', '\\x00', now());
                """);

            await migrator.MigrateAsync();

            var hosts = await db.Database
                .SqlQueryRaw<string>("select name || '=' || array_to_string(array(select unnest(allowed_hosts) order by 1), ',') as \"Value\" from vault_secrets order by name")
                .ToListAsync();
            // The explicit port stays (host:port admits that port only), the IPv6 literal is written the way bindings are, and the
            // secret two live connectors share goes to the hosts of both.
            hosts.Should().Equal("brevo-api-key=", "old-key=", "shop-key=2001:db8::1:9443,auth.example,second.example,shop.example:8443");
            string[] bound = ["2001:db8::1:9443", "auth.example", "second.example", "shop.example:8443"];
            SecretHosts.Normalize("[2001:db8::1]:9443").Should().Be("2001:db8::1:9443");
            SecretHosts.Allow(bound, new Uri("https://[2001:db8::1]:9443/api/products")).Should().BeTrue();
            SecretHosts.Allow(bound, new Uri("https://shop.example:8443/wp-json/x")).Should().BeTrue();
            SecretHosts.Allow(bound, new Uri("https://shop.example/wp-json/x")).Should().BeFalse();
        }
        finally
        {
            await migrator.MigrateAsync();
            await database.ResetAsync();
        }
    }
}
