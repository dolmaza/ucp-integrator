using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Orders;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasConversion(id => id.Value, value => new OrderId(value));
        builder.Property(o => o.PlatformOrderRef).HasMaxLength(512);
        builder.Property(o => o.CheckoutSessionId).HasConversion(id => id.Value, value => new CheckoutSessionId(value)).HasMaxLength(64);
        builder.Property(o => o.AgentProfileUrl).HasMaxLength(2048);
        builder.Property(o => o.Currency).HasMaxLength(3);
        builder.Property(o => o.Label).HasMaxLength(128);
        builder.Property(o => o.Url).HasMaxLength(2048);
        builder.Property(o => o.State).HasConversion<string>().HasMaxLength(16);
        builder.OwnsOne(o => o.Shipment, shipment =>
        {
            shipment.Property(s => s.Carrier).HasColumnName("shipment_carrier").HasMaxLength(128);
            shipment.Property(s => s.TrackingNumber).HasColumnName("shipment_tracking_number").HasMaxLength(256);
            shipment.Property(s => s.TrackingUrl).HasColumnName("shipment_tracking_url").HasMaxLength(2048);
            shipment.Ignore(s => s.IsEmpty);
        });
        builder.Navigation(o => o.Shipment).IsRequired(false);
        builder.Property(o => o.Revision).IsConcurrencyToken();
        builder.Property(o => o.CreatedAt);
        builder.Ignore(o => o.DomainEvents);

        builder.HasIndex(o => o.PlatformOrderRef).IsUnique();
        builder.HasIndex(o => o.CheckoutSessionId);
        builder.HasIndex(o => o.UpdatedAt);
    }
}
