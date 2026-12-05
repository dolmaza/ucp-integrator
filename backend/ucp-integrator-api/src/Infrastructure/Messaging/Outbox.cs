using System.Text.Json;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Messaging;

internal sealed class Outbox(UcpIntegratorDbContext db, TimeProvider clock) : IOutbox
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Enqueue<TMessage>(TMessage message)
        where TMessage : IIntegrationMessage =>
        db.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = Guid.CreateVersion7(),
            Type = TMessage.MessageType,
            Payload = JsonSerializer.Serialize(message, Json),
            CreatedAt = clock.GetUtcNow(),
        });
}
