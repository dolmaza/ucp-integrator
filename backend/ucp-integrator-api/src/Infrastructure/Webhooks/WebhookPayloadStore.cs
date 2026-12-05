using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Domain.Webhooks;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.Webhooks;

internal sealed class WebhookPayloadStore(UcpIntegratorDbContext db, PiiProtector protector) : IWebhookPayloadStore
{
    private const string Purpose = "webhook_payloads.content";

    public void Add(WebhookDeliveryId id, string body) =>
        db.WebhookPayloads.Add(new StoredWebhookPayload { DeliveryId = id, Content = protector.Seal(body, Purpose) });

    public async Task<string?> GetAsync(WebhookDeliveryId id, CancellationToken cancellationToken)
    {
        var stored = db.WebhookPayloads.Local.FirstOrDefault(p => p.DeliveryId == id)
                     ?? await db.WebhookPayloads.AsNoTracking().FirstOrDefaultAsync(p => p.DeliveryId == id, cancellationToken);
        return stored is null ? null : protector.Open(stored.Content, Purpose);
    }
}
