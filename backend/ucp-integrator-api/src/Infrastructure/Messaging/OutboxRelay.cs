using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace UcpIntegrator.Infrastructure.Messaging;

/// <summary>
/// Publishes committed outbox messages to RabbitMQ, oldest first, and marks each published once the broker confirmed
/// it. Rows are taken with <c>for update skip locked</c>, so several Workers share the outbox without publishing a row
/// twice; a crash between the confirm and the mark publishes it again, which consumers tolerate (at least once).
/// </summary>
internal sealed partial class OutboxRelay(
    NpgsqlDataSource dataSource, RabbitMqConnection rabbit, TimeProvider clock, ILogger<OutboxRelay> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        IChannel? channel = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            int published;
            try
            {
                channel ??= await rabbit.CreateChannelAsync(stoppingToken);
                published = await RelayBatchAsync(channel, stoppingToken);
            }
            catch (Exception exception) when (exception is NpgsqlException or BrokerUnreachableException or OperationInterruptedException
                                                  or AlreadyClosedException or PublishException or TimeoutException)
            {
                LogFailed(logger, exception.Message);
                if (channel is not null)
                {
                    await channel.DisposeAsync();
                    channel = null;
                }

                published = 0;
                await Task.Delay(TimeSpan.FromSeconds(5), clock, stoppingToken);
            }

            if (published < rabbit.Options.OutboxBatchSize)
            {
                await Task.Delay(rabbit.Options.OutboxPollInterval, clock, stoppingToken);
            }
        }

        if (channel is not null)
        {
            await channel.DisposeAsync();
        }
    }

    internal async Task<int> RelayBatchAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var messages = (await connection.QueryAsync<Row>(new CommandDefinition(
            """
            select id, message_id, type, payload::text as payload from outbox_messages
            where published_at is null
            order by id
            limit @limit
            for update skip locked
            """,
            new { limit = rabbit.Options.OutboxBatchSize },
            transaction,
            cancellationToken: cancellationToken))).ToList();
        if (messages.Count == 0)
        {
            return 0;
        }

        foreach (var message in messages)
        {
            var properties = new BasicProperties
            {
                Persistent = true,
                MessageId = message.MessageId.ToString(),
                Type = message.Type,
                ContentType = "application/json",
            };
            await channel.BasicPublishAsync(
                rabbit.Options.Exchange, message.Type, mandatory: true, properties, System.Text.Encoding.UTF8.GetBytes(message.Payload), cancellationToken);
        }

        await connection.ExecuteAsync(new CommandDefinition(
            "update outbox_messages set published_at = @now where id = any(@ids)",
            new { now = clock.GetUtcNow(), ids = messages.Select(m => m.Id).ToArray() },
            transaction,
            cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
        return messages.Count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox relay paused; it resumes in a few seconds: {Detail}")]
    private static partial void LogFailed(ILogger logger, string detail);

    private sealed class Row
    {
        public long Id { get; init; }

        public Guid MessageId { get; init; }

        public string Type { get; init; } = string.Empty;

        public string Payload { get; init; } = string.Empty;
    }
}
