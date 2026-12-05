using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class PaymentSettingsConfiguration : IEntityTypeConfiguration<PaymentSettings>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<PaymentSettings> builder)
    {
        builder.ToTable("payment_settings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Revision).IsConcurrencyToken();
        builder.Property(s => s.LiabilityAcceptedBy).HasMaxLength(64);
        builder.Property(s => s.SavedCardCategories).HasColumnType("text[]");
        builder.Property(s => s.Wallet)
            .HasColumnName("wallet_handler")
            .HasColumnType("jsonb")
            .HasConversion(
                w => w == null ? null : JsonSerializer.Serialize(w, Json),
                s => s == null ? null : JsonSerializer.Deserialize<WalletHandler>(s, Json));
        builder.Ignore(s => s.DomainEvents);
    }
}
