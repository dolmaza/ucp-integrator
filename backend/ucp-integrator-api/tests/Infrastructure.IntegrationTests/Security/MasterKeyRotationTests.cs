using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Infrastructure.Linking;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.Security.KeyVault;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Security;

/// <summary>Rotating the master key (security review M8): list the old key as previous, re-seal, remove it.</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class MasterKeyRotationTests(PostgresDatabase database) : IAsyncLifetime
{
    private const string Phone = "+995555123456";

    private readonly string _oldKey = TestPii.NewKey();
    private readonly string _newKey = TestPii.NewKey();

    public Task InitializeAsync() => database.ResetAsync();

    public async Task DisposeAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("delete from identity_links; delete from vault_secrets");
    }

    [Fact]
    public async Task AfterAReseal_EverythingIsUnderTheNewKey_AndTheOldKeyCanGo()
    {
        var linkId = await SeedUnderTheOldKeyAsync();

        await using (var db = database.CreateDb())
        {
            var rotation = Rotation(db, _newKey, _oldKey);
            var before = await rotation.StatusAsync(CancellationToken.None);
            before.Stale.Should().Be(2);
            before.PreviousKeyIds.Should().ContainSingle();

            var report = await rotation.ResealAsync(CancellationToken.None);

            report.Resealed.Should().Be(2);
            report.Unreadable.Should().Be(0);
            report.RehashedPhones.Should().Be(1);
            report.Status.Stale.Should().Be(0);
            (await rotation.ResealAsync(CancellationToken.None)).Should().BeEquivalentTo(new { Resealed = 0L, Unreadable = 0L, RehashedPhones = 0L });
        }

        // The new key alone now reads everything.
        await using var after = database.CreateDb();
        var ring = TestPii.Ring(_newKey);
        var protector = new LinkingProtector(new PiiProtector(ring));
        (await Store(after, ring).GetAsync("shop-key", CancellationToken.None)).Should().Equal("value"u8.ToArray());
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var link = await connection.QuerySingleAsync<(string SealedProfile, string PhoneHash)>(
            "select sealed_profile, phone_hash from identity_links where id = @linkId", new { linkId });
        protector.OpenProfile(link.SealedProfile)!.Phone.Should().Be(Phone);
        link.PhoneHash.Should().Be(protector.HashPhone(Phone));
    }

    [Fact]
    public async Task WithoutThePreviousKey_NothingIsOverwritten_AndItIsCounted()
    {
        await SeedUnderTheOldKeyAsync();

        await using var db = database.CreateDb();
        var report = await Rotation(db, _newKey).ResealAsync(CancellationToken.None);

        report.Resealed.Should().Be(0);
        report.Unreadable.Should().Be(2);
        report.Status.Stale.Should().Be(2);

        await using var again = database.CreateDb();
        (await Store(again, TestPii.Ring(_oldKey)).GetAsync("shop-key", CancellationToken.None)).Should().Equal("value"u8.ToArray());
    }

    [Fact]
    public async Task ASecretFromBeforeKeyIds_IsReadAndThenGivenOne()
    {
        await using (var db = database.CreateDb())
        {
            await Store(db, TestPii.Ring(_oldKey)).SetAsync("shop-key", "value"u8.ToArray(), CancellationToken.None);
            await db.Database.ExecuteSqlRawAsync("update vault_secrets set key_id = null");
        }

        await using var rotating = database.CreateDb();
        var ring = TestPii.Ring(_newKey, _oldKey);
        (await Store(rotating, ring).GetAsync("shop-key", CancellationToken.None)).Should().Equal("value"u8.ToArray());
        (await Store(rotating, ring).ResealAsync(CancellationToken.None)).Should().Be((1, 0));
        (await Store(rotating, ring).CountByKeyAsync(CancellationToken.None)).Should().ContainKey(ring.Current.Id).And.HaveCount(1);
    }

    [Fact]
    public async Task EverySealedColumn_IsOnTheRotationList()
    {
        await using var db = database.CreateDb();
        var listed = MasterKeyRotation.Columns.Select(c => c.Store).ToHashSet();

        var sealedColumns = db.Model.GetEntityTypes()
            .SelectMany(e => e.GetProperties().Select(p => $"{e.GetTableName()}.{p.GetColumnName()}"))
            .Where(c => c.Contains("sealed", StringComparison.Ordinal));

        sealedColumns.Should().OnlyContain(c => listed.Contains(c));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        foreach (var column in MasterKeyRotation.Columns)
        {
            // Every listed column exists, so the re-seal's SQL runs against the real schema.
            await connection.ExecuteScalarAsync<long>($"select count({column.Column}) from {column.Table}");
        }
    }

    private async Task<Guid> SeedUnderTheOldKeyAsync()
    {
        var ring = TestPii.Ring(_oldKey);
        var protector = new LinkingProtector(new PiiProtector(ring));
        await using (var db = database.CreateDb())
        {
            await Store(db, ring).SetAsync("shop-key", "value"u8.ToArray(), CancellationToken.None);
        }

        var id = Guid.NewGuid();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        // The link's agent and client do not matter here; skip the foreign keys for this insert.
        await connection.ExecuteAsync("set local session_replication_role = replica", transaction: transaction);
        await connection.ExecuteAsync(
            """
            insert into identity_links (id, agent_id, client_id, created_at, customer_ref, linked_at, locale, masked_phone, phone_hash, revision, sealed_profile, scopes)
            values (@id, @other, @other, now(), 'cust_1', now(), 'en', '+995 *** ** 56', @hash, 1, @profile, '{}')
            """,
            new { id, other = Guid.NewGuid(), hash = protector.HashPhone(Phone), profile = protector.Seal(new LinkedProfile(Phone, "Nino", "nino@example.ge")) },
            transaction);
        await transaction.CommitAsync();
        return id;
    }

    private MasterKeyRotation Rotation(UcpIntegratorDbContext db, string current, params string[] previous)
    {
        var ring = TestPii.Ring(current, previous);
        return new MasterKeyRotation(database.DataSource, new PiiProtector(ring), ring, Store(db, ring));
    }

    private static VaultStore Store(UcpIntegratorDbContext db, MasterKeyRing ring) => new(db, ring, TimeProvider.System, NullLogger<VaultStore>.Instance);
}
