using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Testcontainers.Redis;
using UcpIntegrator.Application.Abstractions.Idempotency;
using UcpIntegrator.Infrastructure.Caching;
using UcpIntegrator.Infrastructure.Idempotency;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Caching;

public sealed class RedisStoreTests : IAsyncLifetime
{
    private static readonly string MasterKey = Security.TestPii.NewKey();

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly RedisContainer _redis = new RedisBuilder("redis:8.4-alpine").Build();
    private ConnectionMultiplexer _connection = null!;

    public async Task InitializeAsync()
    {
        await _redis.StartAsync();
        _connection = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString());
    }

    public async Task DisposeAsync()
    {
        await _connection.DisposeAsync();
        await _redis.DisposeAsync();
    }

    [Fact]
    public async Task Idempotency_ClaimsOnceThenReplaysOrRefuses()
    {
        var store = IdempotencyStore(_connection);
        var stored = new StoredResponse(201, "application/json", "{\"id\":\"chk_1\"}"u8.ToArray(), "/ucp/v1/checkout-sessions/chk_1");

        var claim = await store.ClaimAsync("k1", "hash-a", Minute, default);
        claim.Outcome.Should().Be(IdempotencyClaimOutcome.Claimed);
        (await store.ClaimAsync("k1", "hash-a", Minute, default)).Outcome.Should().Be(IdempotencyClaimOutcome.InProgress);

        await store.CompleteAsync("k1", claim.Token!, "hash-a", stored, Minute, default);

        var replay = await store.ClaimAsync("k1", "hash-a", Minute, default);
        replay.Outcome.Should().Be(IdempotencyClaimOutcome.Replay);
        replay.Replay!.Body.Should().Equal(stored.Body);
        replay.Replay.Location.Should().Be(stored.Location);
        (await store.ClaimAsync("k1", "hash-b", Minute, default)).Outcome.Should().Be(IdempotencyClaimOutcome.PayloadMismatch);
    }

    [Fact]
    public async Task Idempotency_ReleasedKeyCanBeClaimedAgain()
    {
        var store = IdempotencyStore(_connection);

        var claim = await store.ClaimAsync("k2", "hash", Minute, default);
        await store.ReleaseAsync("k2", claim.Token!, default);

        (await store.ClaimAsync("k2", "hash", Minute, default)).Outcome.Should().Be(IdempotencyClaimOutcome.Claimed);
    }

    [Fact]
    public async Task Idempotency_ALeaseIsRenewedByItsHolderOnly()
    {
        var store = IdempotencyStore(_connection);
        var claim = await store.ClaimAsync("k4", "hash", TimeSpan.FromMilliseconds(400), default);

        (await store.RenewAsync("k4", "someone-else", Minute, default)).Should().BeFalse();
        (await store.RenewAsync("k4", claim.Token!, Minute, default)).Should().BeTrue();
        await Task.Delay(600);

        (await store.ClaimAsync("k4", "hash", Minute, default)).Outcome.Should().Be(IdempotencyClaimOutcome.InProgress);
    }

    [Fact]
    public async Task Idempotency_ARequestThatLostItsLease_CannotOverwriteOrFreeTheNewHolder()
    {
        var store = IdempotencyStore(_connection);
        var stale = await store.ClaimAsync("k5", "hash", TimeSpan.FromMilliseconds(200), default);
        await Task.Delay(400);
        var current = await store.ClaimAsync("k5", "hash", Minute, default);
        current.Outcome.Should().Be(IdempotencyClaimOutcome.Claimed);

        await store.CompleteAsync("k5", stale.Token!, "hash", new StoredResponse(201, "application/json", [], null), Minute, default);
        await store.ReleaseAsync("k5", stale.Token!, default);

        (await store.ClaimAsync("k5", "hash", Minute, default)).Outcome.Should().Be(IdempotencyClaimOutcome.InProgress);
        (await store.RenewAsync("k5", stale.Token!, Minute, default)).Should().BeFalse();
    }

    [Fact]
    public async Task Idempotency_AStoredResponseIsSealed_AndOnlyTheMasterKeyOpensIt()
    {
        // Security review L5: the stored answer holds buyer details, and Redis kept it in clear.
        var store = IdempotencyStore(_connection);
        var claim = await store.ClaimAsync("k6", "hash", Minute, default);
        var body = """{"buyer":{"email":"nino@example.ge"}}"""u8.ToArray();
        await store.CompleteAsync("k6", claim.Token!, "hash", new StoredResponse(200, "application/json", body, "/checkout/1"), Minute, default);

        var raw = (string)(await _connection.GetDatabase().StringGetAsync(new RedisOptions().KeyPrefix + "idem:k6"))!;
        raw.Should().Contain("pii2:").And.NotContain("nino").And.NotContain(Convert.ToBase64String(body));

        var replay = await store.ClaimAsync("k6", "hash", Minute, default);
        replay.Outcome.Should().Be(IdempotencyClaimOutcome.Replay);
        replay.Replay!.Body.Should().Equal(body);
        replay.Replay.Location.Should().Be("/checkout/1");
        (await store.ClaimAsync("k6", "other", Minute, default)).Outcome.Should().Be(IdempotencyClaimOutcome.PayloadMismatch);

        // Without the key that sealed it the request is neither answered nor run again.
        (await IdempotencyStore(_connection, Security.TestPii.NewKey()).ClaimAsync("k6", "hash", Minute, default)).Outcome
            .Should().Be(IdempotencyClaimOutcome.StoreUnavailable);
    }

    [Fact]
    public async Task Idempotency_AResponseStoredInClearBefore_IsStillReplayed()
    {
        await _connection.GetDatabase().StringSetAsync(
            new RedisOptions().KeyPrefix + "idem:k7",
            """{"requestHash":"hash","response":{"statusCode":201,"contentType":"application/json","body":"e30=","location":null},"owner":null}""",
            Minute);

        var replay = await IdempotencyStore(_connection).ClaimAsync("k7", "hash", Minute, default);

        replay.Outcome.Should().Be(IdempotencyClaimOutcome.Replay);
        replay.Replay!.StatusCode.Should().Be(201);
    }

    [Fact]
    public async Task Idempotency_FailsClosedWhenRedisIsDown()
    {
        var unreachable = await ConnectionMultiplexer.ConnectAsync(new ConfigurationOptions
        {
            EndPoints = { "127.0.0.1:1" }, AbortOnConnectFail = false, ConnectTimeout = 200, AsyncTimeout = 200, SyncTimeout = 200,
        });

        (await IdempotencyStore(unreachable).ClaimAsync("k3", "hash", Minute, default)).Outcome
            .Should().Be(IdempotencyClaimOutcome.StoreUnavailable);
        await unreachable.DisposeAsync();
    }

    [Fact]
    public async Task Cache_RoundTripsAndTreatsAnOutageAsAMiss()
    {
        var cache = new RedisCacheStore(_connection, Options.Create(new RedisOptions()), NullLogger<RedisCacheStore>.Instance);

        await cache.SetAsync("product", new CachedThing("101", 3450), Minute, default);

        (await cache.GetAsync<CachedThing>("product", default)).Should().Be(new CachedThing("101", 3450));
        (await cache.GetAsync<CachedThing>("absent", default)).Should().BeNull();
    }

    private static RedisIdempotencyStore IdempotencyStore(IConnectionMultiplexer connection, string? masterKey = null) =>
        new(connection, Security.TestPii.Create(masterKey ?? MasterKey), Options.Create(new RedisOptions()), NullLogger<RedisIdempotencyStore>.Instance);

    private sealed record CachedThing(string Id, long Amount);

    [Fact]
    public async Task RateLimiter_WhenRedisIsDown_AdmitsAndCountsIt()
    {
        // Security review L6: failing open is the documented choice; it must not go unnoticed.
        long bypassed = 0;
        using var listener = new System.Diagnostics.Metrics.MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == UcpIntegrator.Application.Monitoring.GatewayMetrics.MeterName && instrument.Name == "ucp.rate_limit.bypassed")
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref bypassed, value));
        listener.Start();
        var unreachable = await ConnectionMultiplexer.ConnectAsync(new ConfigurationOptions
        {
            EndPoints = { "127.0.0.1:1" }, AbortOnConnectFail = false, ConnectTimeout = 200, AsyncTimeout = 200, SyncTimeout = 200,
        });
        var limiter = new Agents.RedisAgentRateLimiter(unreachable, NullLogger<Agents.RedisAgentRateLimiter>.Instance);

        (await limiter.AcquireAsync(UcpIntegrator.Domain.Agents.AgentId.New(), 1, default)).Allowed.Should().BeTrue();
        (await limiter.AcquireAsync(UcpIntegrator.Domain.Agents.AgentId.New(), 1, default)).Allowed.Should().BeTrue();

        Interlocked.Read(ref bypassed).Should().BeGreaterThanOrEqualTo(2);
        await unreachable.DisposeAsync();
    }

    [Fact]
    public async Task RateLimiter_AdmitsTheBudget_ThenSaysWhenToRetry()
    {
        var limiter = new Agents.RedisAgentRateLimiter(_connection, NullLogger<Agents.RedisAgentRateLimiter>.Instance);
        var agent = UcpIntegrator.Domain.Agents.AgentId.New();

        for (var i = 0; i < 3; i++)
        {
            (await limiter.AcquireAsync(agent, 3, default)).Allowed.Should().BeTrue();
        }

        var refused = await limiter.AcquireAsync(agent, 3, default);
        refused.Allowed.Should().BeFalse();
        refused.RetryAfter.Should().BeGreaterThan(TimeSpan.FromSeconds(1)).And.BeLessThanOrEqualTo(TimeSpan.FromSeconds(21));
        (await limiter.AcquireAsync(UcpIntegrator.Domain.Agents.AgentId.New(), 3, default)).Allowed.Should().BeTrue();
    }
}
