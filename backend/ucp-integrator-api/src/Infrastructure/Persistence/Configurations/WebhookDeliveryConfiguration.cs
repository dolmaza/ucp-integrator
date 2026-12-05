using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class WebhookDeliveryConfiguration : IEntityTypeConfiguration<WebhookDelivery>
{
    public void Configure(EntityTypeBuilder<WebhookDelivery> builder)
    {
        builder.ToTable("webhook_deliveries");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasConversion(id => id.Value, value => new WebhookDeliveryId(value));
        builder.Property(d => d.OrderId).HasConversion(id => id.Value, value => new OrderId(value));
        builder.Property(d => d.PlatformOrderRef).HasMaxLength(512);
        builder.Property(d => d.AgentProfileUrl).HasMaxLength(2048);
        builder.Property(d => d.Url).HasMaxLength(2048);
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(d => d.LastError).HasMaxLength(WebhookDelivery.MaxErrorLength);
        builder.Property(d => d.Revision).IsConcurrencyToken();
        builder.Property(d => d.OrderRevision);
        builder.Property(d => d.OccurredAt);
        builder.Property(d => d.CreatedAt);
        builder.Ignore(d => d.DomainEvents);

        builder.HasOne<Order>().WithMany().HasForeignKey(d => d.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(d => new { d.OrderId, d.OrderRevision }).IsUnique();
        builder.HasIndex(d => d.NextAttemptAt).HasFilter("status = 'Pending'");
        builder.HasIndex(d => new { d.Status, d.CreatedAt });
    }
}
