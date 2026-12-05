using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;
using UcpIntegrator.Application.Abstractions.Messaging;

namespace UcpIntegrator.Infrastructure.Messaging;

/// <summary>
/// Hands each message on the Worker's queue to its <see cref="IMessageHandler{TMessage}"/>, in a scope of its own. A
/// message whose handler fails goes to the delay queue and comes back after the retry delay; after
/// <see cref="RabbitMqOptions.MaxAttempts"/> it is parked for a person to look at. Either way it leaves the work queue,
/// so one bad message never blocks the rest.
/// </summary>
internal sealed partial class MessageConsumer(
    IServiceScopeFactory scopes, RabbitMqConnection rabbit, ILogger<MessageConsumer> logger) : BackgroundService
{
    private const string AttemptHeader = "x-attempt";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var channel = await rabbit.CreateChannelAsync(stoppingToken);
                await channel.BasicQosAsync(0, rabbit.Options.Prefetch, global: false, stoppingToken);
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += (_, delivery) => OnReceivedAsync(channel, delivery, stoppingToken);
                await channel.BasicConsumeAsync(rabbit.Options.Queue, autoAck: false, consumer, stoppingToken);
                while (channel.IsOpen && !stoppingToken.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                }
            }
            catch (Exception exception) when (exception is BrokerUnreachableException or OperationInterruptedException or AlreadyClosedException)
            {
                LogDisconnected(logger, exception.Message);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task OnReceivedAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        var attempt = Attempt(delivery.BasicProperties) + 1;
        var type = delivery.BasicProperties.Type;
        try
        {
            await HandleAsync(type, delivery.Body, stoppingToken);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, CancellationToken.None);
        }
        catch (Exception exception)
        {
            var park = attempt >= rabbit.Options.MaxAttempts || exception is UnknownMessageException or JsonException;
            if (park)
            {
                LogParked(logger, type ?? "(none)", attempt, exception);
            }
            else
            {
                LogRetrying(logger, type ?? "(none)", attempt, exception.Message);
            }

            var properties = new BasicProperties(delivery.BasicProperties)
            {
                Headers = new Dictionary<string, object?>(delivery.BasicProperties.Headers ?? new Dictionary<string, object?>()) { [AttemptHeader] = attempt },
            };
            await channel.BasicPublishAsync(
                string.Empty, park ? rabbit.Options.ParkedQueue : rabbit.Options.RetryQueue, mandatory: true, properties, delivery.Body, stoppingToken);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
        }
    }

    internal async Task HandleAsync(string? type, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        var messageType = MessageTypes.Find(type) ?? throw new UnknownMessageException(type);
        var message = JsonSerializer.Deserialize(body.Span, messageType, Outbox.Json) ?? throw new JsonException("The message body is null.");
        await using var scope = scopes.CreateAsyncScope();
        var handlerType = typeof(IMessageHandler<>).MakeGenericType(messageType);
        var handler = scope.ServiceProvider.GetRequiredService(handlerType);
        await (Task)handlerType.GetMethod("HandleAsync")!.Invoke(handler, [message, cancellationToken])!;
    }

    private static int Attempt(IReadOnlyBasicProperties properties) =>
        properties.Headers?.TryGetValue(AttemptHeader, out var value) == true && value is int attempt ? attempt : 0;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {Type} failed on attempt {Attempt}; it comes back after the retry delay: {Detail}")]
    private static partial void LogRetrying(ILogger logger, string type, int attempt, string detail);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {Type} parked after attempt {Attempt}")]
    private static partial void LogParked(ILogger logger, string type, int attempt, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message consumer lost RabbitMQ; reconnecting: {Detail}")]
    private static partial void LogDisconnected(ILogger logger, string detail);

    private sealed class UnknownMessageException(string? type) : Exception($"No handler knows message type '{type}'.");
}
