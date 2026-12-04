using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Infrastructure.Identity;
using UcpIntegrator.Infrastructure.Identity.RefreshTokens;
using UcpIntegrator.Infrastructure.Identity.Tokens;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Identity;

public sealed class RefreshTokenStoreTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.1").Build();
    private readonly Guid _userId = Guid.CreateVersion7();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = CreateDb();
        await db.Database.MigrateAsync();
        db.Users.Add(new AdminUser { Id = _userId, UserName = "u@test", Email = "u@test" });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task Issue_PersistsOnlyTheHash()
    {
        await using var db = CreateDb();

        var issued = await CreateStore(db).IssueAsync(_userId, Guid.NewGuid(), CancellationToken.None);

        var stored = await db.RefreshTokens.AsNoTracking().SingleAsync();
        stored.TokenHash.Should().HaveCount(32);
        System.Text.Encoding.UTF8.GetString(stored.TokenHash).Should().NotContain(issued!.Value);
    }

    [Fact]
    public async Task Redeem_Twice_ReportsReuse()
    {
        await using var db = CreateDb();
        var store = CreateStore(db);
        var familyId = Guid.NewGuid();
        var issued = await store.IssueAsync(_userId, familyId, CancellationToken.None);

        var first = await store.RedeemAsync(issued!.Value, CancellationToken.None);
        var second = await store.RedeemAsync(issued!.Value, CancellationToken.None);

        first.Should().Be(new RefreshTokenRedemption.Redeemed(_userId, familyId));
        second.Should().Be(new RefreshTokenRedemption.Reused(_userId, familyId));
    }

    [Fact]
    public async Task ConcurrentRedemptions_OnlyOneWins()
    {
        string raw;
        await using (var db = CreateDb())
        {
            raw = (await CreateStore(db).IssueAsync(_userId, Guid.NewGuid(), CancellationToken.None))!.Value;
        }

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var db = CreateDb();
            return await CreateStore(db).RedeemAsync(raw, CancellationToken.None);
        }));

        outcomes.OfType<RefreshTokenRedemption.Redeemed>().Should().ContainSingle();
    }

    [Fact]
    public async Task RevokedFamily_RejectsEveryMember()
    {
        await using var db = CreateDb();
        var store = CreateStore(db);
        var familyId = Guid.NewGuid();
        var issued = await store.IssueAsync(_userId, familyId, CancellationToken.None);

        await store.RevokeFamilyOfAsync(issued!.Value, CancellationToken.None);

        (await store.RedeemAsync(issued!.Value, CancellationToken.None)).Should().BeOfType<RefreshTokenRedemption.Rejected>();
    }

    [Fact]
    public async Task Issue_IntoRevokedFamily_IsRefused()
    {
        await using var db = CreateDb();
        var store = CreateStore(db);
        var familyId = Guid.NewGuid();
        await store.IssueAsync(_userId, familyId, CancellationToken.None);
        await store.RevokeFamilyAsync(familyId, CancellationToken.None);

        (await store.IssueAsync(_userId, familyId, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task ReplayRevokingBeforeTheWinnerIssues_LeavesNoLiveSuccessor()
    {
        // The interleaving of a replay racing a legitimate rotation: both redeem the same token, the loser
        // revokes the family, and only then does the winner try to mint its successor.
        await using var db = CreateDb();
        var store = CreateStore(db);
        var familyId = Guid.NewGuid();
        var raw = (await store.IssueAsync(_userId, familyId, CancellationToken.None))!.Value;

        (await store.RedeemAsync(raw, CancellationToken.None)).Should().BeOfType<RefreshTokenRedemption.Redeemed>();
        (await store.RedeemAsync(raw, CancellationToken.None)).Should().BeOfType<RefreshTokenRedemption.Reused>();
        await store.RevokeFamilyAsync(familyId, CancellationToken.None);
        var successor = await store.IssueAsync(_userId, familyId, CancellationToken.None);

        successor.Should().BeNull();
        (await db.RefreshTokens.AnyAsync(t => t.FamilyId == familyId && t.RevokedAt == null)).Should().BeFalse();
    }

    [Fact]
    public async Task ExpiredToken_IsRejected()
    {
        await using var db = CreateDb();
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        var store = CreateStore(db, clock);
        var issued = await store.IssueAsync(_userId, Guid.NewGuid(), CancellationToken.None);

        clock.Advance(TimeSpan.FromDays(8));

        (await store.RedeemAsync(issued!.Value, CancellationToken.None)).Should().BeOfType<RefreshTokenRedemption.Rejected>();
    }

    [Fact]
    public async Task UnknownToken_IsRejected()
    {
        await using var db = CreateDb();

        var outcome = await CreateStore(db).RedeemAsync("never-issued", CancellationToken.None);

        outcome.Should().BeOfType<RefreshTokenRedemption.Rejected>();
    }

    private UcpIntegratorDbContext CreateDb() => new(new DbContextOptionsBuilder<UcpIntegratorDbContext>()
        .UseNpgsql(_postgres.GetConnectionString())
        .UseSnakeCaseNamingConvention()
        .Options);

    private static RefreshTokenStore CreateStore(UcpIntegratorDbContext db, TimeProvider? clock = null) =>
        new(db, Options.Create(new JwtOptions()), clock ?? TimeProvider.System);

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
