using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testcontainers.RabbitMq;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Orders.Messages;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Infrastructure.Messaging;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Messaging;

/// <summary>The outbox relayed to a real broker and consumed back: what the Worker does between an order change and its webhook.</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class RabbitMqMessagingTests(PostgresDatabase database) : IAsyncLifetime
{
    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4.2-alpine").Build();

    public async Task InitializeAsync()
    {
        await database.ResetAsync();
        await _rabbit.StartAsync();
    }

    public async Task DisposeAsync() => await _rabbit.DisposeAsync();

    [Fact]
    public async Task AnOutboxMessage_IsPublishedOnce_AndReachesItsHandler()
    {
        var handled = new ConcurrentQueue<OrderChangedMessage>();
        var options = Options(queue: "roundtrip");
        await using var connection = new RabbitMqConnection(options);
        var message = new OrderChangedMessage(Guid.CreateVersion7(), 3);
        await EnqueueAsync(message);

        var relay = new OutboxRelay(database.DataSource, connection, TimeProvider.System, NullLogger<OutboxRelay>.Instance);
        await using (var channel = await connection.CreateChannelAsync(default))
        {
            (await relay.RelayBatchAsync(channel, default)).Should().Be(1);
            (await relay.RelayBatchAsync(channel, default)).Should().Be(0, "a published message is not published again");
        }

        using var consumer = Consumer(connection, new Capturing(handled));
        await consumer.StartAsync(default);
        await WaitUntil(() => !handled.IsEmpty);
        await consumer.StopAsync(default);

        handled.Should().ContainSingle().Which.Should().Be(message);
    }

    [Fact]
    public async Task AMessageThatKeepsFailing_IsRetriedAfterTheDelay_ThenParked()
    {
        var attempts = 0;
        var options = Options(queue: "failing", retryDelay: TimeSpan.FromMilliseconds(200), maxAttempts: 3);
        await using var connection = new RabbitMqConnection(options);
        await EnqueueAsync(new OrderChangedMessage(Guid.CreateVersion7(), 1));
        await using (var channel = await connection.CreateChannelAsync(default))
        {
            await new OutboxRelay(database.DataSource, connection, TimeProvider.System, NullLogger<OutboxRelay>.Instance).RelayBatchAsync(channel, default);
        }

        using var consumer = Consumer(connection, new Failing(() => Interlocked.Increment(ref attempts)));
        await consumer.StartAsync(default);
        await using var probe = await connection.CreateChannelAsync(default);
        await WaitUntil(async () => await probe.MessageCountAsync(options.Value.ParkedQueue) == 1);
        await consumer.StopAsync(default);

        attempts.Should().Be(3);
    }

    private IOptions<RabbitMqOptions> Options(string queue, TimeSpan? retryDelay = null, int maxAttempts = 30) =>
        Microsoft.Extensions.Options.Options.Create(new RabbitMqOptions
        {
            ConnectionString = _rabbit.GetConnectionString(),
            Exchange = "test-" + queue,
            Queue = "test-" + queue,
            RetryDelay = retryDelay ?? TimeSpan.FromSeconds(10),
            MaxAttempts = maxAttempts,
        });

    private async Task EnqueueAsync<T>(T message)
        where T : IIntegrationMessage
    {
        await using var db = database.CreateDb();
        new Outbox(db, TimeProvider.System).Enqueue(message);
        await db.SaveChangesAsync();
    }

    private static MessageConsumer Consumer(RabbitMqConnection connection, IMessageHandler<OrderChangedMessage> handler)
    {
        var services = new ServiceCollection().AddSingleton(handler).BuildServiceProvider();
        return new MessageConsumer(services.GetRequiredService<IServiceScopeFactory>(), connection, NullLogger<MessageConsumer>.Instance);
    }

    private static Task WaitUntil(Func<bool> condition) => WaitUntil(() => Task.FromResult(condition()));

    private static async Task WaitUntil(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!await condition())
        {
            DateTime.UtcNow.Should().BeBefore(deadline, "the condition should hold within 20 seconds");
            await Task.Delay(50);
        }
    }

    private sealed class Capturing(ConcurrentQueue<OrderChangedMessage> handled) : IMessageHandler<OrderChangedMessage>
    {
        public Task HandleAsync(OrderChangedMessage message, CancellationToken cancellationToken)
        {
            handled.Enqueue(message);
            return Task.CompletedTask;
        }
    }

    private sealed class Failing(Action attempted) : IMessageHandler<OrderChangedMessage>
    {
        public Task HandleAsync(OrderChangedMessage message, CancellationToken cancellationToken)
        {
            attempted();
            throw new MessageRetryException(Error.Failure("test.failing", "Always fails."));
        }
    }
}
