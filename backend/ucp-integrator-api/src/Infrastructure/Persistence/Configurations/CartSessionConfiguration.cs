using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Carts;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class CartSessionConfiguration : IEntityTypeConfiguration<CartSession>
{
    public void Configure(EntityTypeBuilder<CartSession> builder)
    {
        builder.ToTable("cart_sessions");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasConversion(id => id.Value, value => new CartSessionId(value)).HasMaxLength(64);
        builder.Property(c => c.PlatformCartRef).HasMaxLength(512);
        builder.Property(c => c.Currency).HasMaxLength(3);
        builder.Property(c => c.AgentProfileUrl).HasMaxLength(2048);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(c => c.Revision).IsConcurrencyToken();
        builder.Property(c => c.CreatedAt);
        builder.Ignore(c => c.DomainEvents);

        builder.HasIndex(c => c.ExpiresAt);
    }
}
