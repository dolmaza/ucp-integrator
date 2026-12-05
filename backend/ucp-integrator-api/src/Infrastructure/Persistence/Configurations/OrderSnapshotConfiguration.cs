using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Infrastructure.Shopping;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class OrderSnapshotConfiguration : IEntityTypeConfiguration<StoredOrderSnapshot>
{
    public void Configure(EntityTypeBuilder<StoredOrderSnapshot> builder)
    {
        builder.ToTable("checkout_order_snapshots");
        builder.HasKey(s => s.CheckoutSessionId);
        builder.Property(s => s.CheckoutSessionId).HasConversion(id => id.Value, value => new CheckoutSessionId(value)).HasMaxLength(64);
        builder.HasOne<CheckoutSession>()
            .WithOne()
            .HasForeignKey<StoredOrderSnapshot>(s => s.CheckoutSessionId)
            .HasPrincipalKey<CheckoutSession>(c => c.Id)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
