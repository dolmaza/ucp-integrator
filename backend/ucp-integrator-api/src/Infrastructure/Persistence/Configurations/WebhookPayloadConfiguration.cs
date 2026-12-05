using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Webhooks;
using UcpIntegrator.Infrastructure.Webhooks;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class WebhookPayloadConfiguration : IEntityTypeConfiguration<StoredWebhookPayload>
{
    public void Configure(EntityTypeBuilder<StoredWebhookPayload> builder)
    {
        builder.ToTable("webhook_payloads");
        builder.HasKey(p => p.DeliveryId);
        builder.Property(p => p.DeliveryId).HasConversion(id => id.Value, value => new WebhookDeliveryId(value));
        builder.HasOne<WebhookDelivery>().WithOne().HasForeignKey<StoredWebhookPayload>(p => p.DeliveryId).OnDelete(DeleteBehavior.Cascade);
    }
}
