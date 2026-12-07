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
        builder.Property(s => s.Ap2Negotiated).HasColumnName("ap2_negotiated");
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
        builder.Property(s => s.PlatformOrderRef).HasMaxLength(512);
        builder.Property(s => s.OrderLabel).HasMaxLength(128);
        builder.Property(s => s.OrderUrl).HasMaxLength(2048);
        builder.Property(s => s.PaymentPath).HasConversion<string>().HasMaxLength(32);
        builder.Property(s => s.PaymentHandlerId).HasMaxLength(128);
        builder.Property(s => s.PaymentUrl).HasMaxLength(2048);
        builder.Property(s => s.LinkedIdentityId).HasMaxLength(128);
        builder.Property(s => s.ChargedCustomerRef).HasMaxLength(256);
        builder.Property(s => s.Revision).IsConcurrencyToken();
        builder.Property(s => s.CreatedAt);
        builder.Ignore(s => s.IsTerminal);
        builder.Ignore(s => s.HasOrder);
        builder.Ignore(s => s.IsAwaitingPayment);
        builder.Ignore(s => s.IsAssessable);
        builder.Ignore(s => s.DomainEvents);

        builder.HasIndex(s => s.CartId);
        builder.HasIndex(s => s.OpenCartId).IsUnique();
        builder.HasIndex(s => s.ExpiresAt);
        // The checkout funnel counts sessions by when they started (ADR-0018).
        builder.HasIndex(s => s.CreatedAt);
        builder.HasIndex(s => s.PlatformOrderRef).HasFilter("platform_order_ref IS NOT NULL");
        builder.HasIndex(s => new { s.ChargedCustomerRef, s.CompletedAt }).HasFilter("charged_customer_ref IS NOT NULL");
    }
}
