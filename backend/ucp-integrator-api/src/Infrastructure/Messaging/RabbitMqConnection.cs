using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace UcpIntegrator.Infrastructure.Messaging;

/// <summary>
/// The Worker's one connection to RabbitMQ, opened on first use with automatic recovery, and the topology it relies
/// on: the exchange, the work queue bound to every message type, the delay queue that feeds failed messages back after
/// <see cref="RabbitMqOptions.RetryDelay"/>, and the parking queue.
/// </summary>
internal sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    public RabbitMqOptions Options => options.Value;

    public bool IsOpen => _connection is { IsOpen: true };

    public async Task<IChannel> CreateChannelAsync(CancellationToken cancellationToken)
    {
        var connection = await ConnectAsync(cancellationToken);
        return await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), cancellationToken);
    }

    private async Task<IConnection> ConnectAsync(CancellationToken cancellationToken)
    {
        if (_connection is { } open)
        {
            return open;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_connection is { } raced)
            {
                return raced;
            }

            var factory = new ConnectionFactory
            {
                Uri = new Uri(Options.ConnectionString),
                AutomaticRecoveryEnabled = true,
                ClientProvidedName = "ucp-integrator-worker",
            };
            var connection = await factory.CreateConnectionAsync(cancellationToken);
            await DeclareTopologyAsync(connection, cancellationToken);
            _connection = connection;
            return connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task DeclareTopologyAsync(IConnection connection, CancellationToken cancellationToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(Options.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(Options.Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(Options.Queue, Options.Exchange, "#", cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            Options.RetryQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-message-ttl"] = (int)Options.RetryDelay.TotalMilliseconds,
                ["x-dead-letter-exchange"] = Options.Exchange,
            },
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(Options.ParkedQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _gate.Dispose();
    }
}
