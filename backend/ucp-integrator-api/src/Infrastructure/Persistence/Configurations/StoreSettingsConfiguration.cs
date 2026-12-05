using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class StoreSettingsConfiguration : IEntityTypeConfiguration<StoreSettings>
{
    public void Configure(EntityTypeBuilder<StoreSettings> builder)
    {
        builder.ToTable("store_settings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Revision).IsConcurrencyToken();
        builder.Ignore(s => s.DomainEvents);

        builder.ComplexProperty(s => s.Profile, profile =>
        {
            profile.Property(p => p.Name).HasColumnName("name").HasMaxLength(StoreProfile.MaxNameLength);
            profile.Property(p => p.Currency).HasColumnName("currency").HasMaxLength(3);
            profile.Property(p => p.StorefrontUrl).HasColumnName("storefront_url").HasMaxLength(StoreProfile.MaxUrlLength);
            profile.Property(p => p.TermsUrl).HasColumnName("terms_url").HasMaxLength(StoreProfile.MaxUrlLength);
            profile.Property(p => p.PrivacyUrl).HasColumnName("privacy_url").HasMaxLength(StoreProfile.MaxUrlLength);
        });
        builder.ComplexProperty(s => s.BuyerFields, fields =>
        {
            fields.Property(f => f.Contact).HasColumnName("require_contact").HasConversion<string>().HasMaxLength(16);
            fields.Property(f => f.FullName).HasColumnName("require_full_name");
            fields.Property(f => f.PersonalId).HasColumnName("require_personal_id");
            fields.Property(f => f.District).HasColumnName("require_district");
            fields.Property(f => f.Landmark).HasColumnName("require_landmark");
        });
    }
}
