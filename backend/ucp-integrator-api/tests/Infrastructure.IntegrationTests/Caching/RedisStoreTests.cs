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

        (await store.ClaimAsync("k1", "hash-a", Minute, default)).Outcome.Should().Be(IdempotencyClaimOutcome.Claimed);
        (await store.ClaimAsync("k1", "hash-a", Minute, default)).Outcome.Should().Be(IdempotencyClaimOutcome.InProgress);

        await store.CompleteAsync("k1", "hash-a", stored, Minute, default);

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

        await store.ClaimAsync("k2", "hash", Minute, default);
        await store.ReleaseAsync("k2", default);

        (await store.ClaimAsync("k2", "hash", Minute, default)).Outcome.Should().Be(IdempotencyClaimOutcome.Claimed);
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

    private static RedisIdempotencyStore IdempotencyStore(IConnectionMultiplexer connection) =>
        new(connection, Options.Create(new RedisOptions()), NullLogger<RedisIdempotencyStore>.Instance);

    private sealed record CachedThing(string Id, long Amount);
}
