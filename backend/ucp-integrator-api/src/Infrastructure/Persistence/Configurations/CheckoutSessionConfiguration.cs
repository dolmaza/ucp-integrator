using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class CheckoutSessionConfiguration : IEntityTypeConfiguration<CheckoutSession>
{
    public void Configure(EntityTypeBuilder<CheckoutSession> builder)
    {
        builder.ToTable("checkout_sessions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasConversion(id => id.Value, value => new CheckoutSessionId(value)).HasMaxLength(64);
        builder.Property(s => s.PlatformCartRef).HasMaxLength(512);
        builder.Property(s => s.Currency).HasMaxLength(3);
        builder.Property(s => s.AgentProfileUrl).HasMaxLength(2048);
        builder.Property(s => s.CartId)
            .HasConversion(new ValueConverter<CartSessionId, string>(id => id.Value, value => new CartSessionId(value)))
            .HasMaxLength(64);
        builder.Property(s => s.OpenCartId)
            .HasConversion(new ValueConverter<CartSessionId, string>(id => id.Value, value => new CartSessionId(value)))
            .HasMaxLength(64);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(s => s.FulfillmentMethod).HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.ShippingDestinationId).HasMaxLength(CheckoutSession.MaxDestinationIdLength);
        builder.Property(s => s.Revision).IsConcurrencyToken();
        builder.Property(s => s.CreatedAt);
        builder.Ignore(s => s.IsTerminal);
        builder.Ignore(s => s.DomainEvents);

        builder.HasIndex(s => s.CartId);
        builder.HasIndex(s => s.OpenCartId).IsUnique();
        builder.HasIndex(s => s.ExpiresAt);
    }
}
