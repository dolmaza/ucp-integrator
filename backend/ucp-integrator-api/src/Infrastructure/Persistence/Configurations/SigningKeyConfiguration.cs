using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.SigningKeys;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class SigningKeyConfiguration : IEntityTypeConfiguration<SigningKey>
{
    public void Configure(EntityTypeBuilder<SigningKey> builder)
    {
        builder.ToTable("signing_keys");
        builder.HasKey(k => k.Id);
        builder.Property(k => k.Id).HasMaxLength(64);
        builder.Property(k => k.X).HasMaxLength(64);
        builder.Property(k => k.Y).HasMaxLength(64);
        builder.Property(k => k.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(k => k.CreatedAt);
        builder.Property(k => k.Revision).IsConcurrencyToken();
        builder.Ignore(k => k.DomainEvents);

        // At most one active key, even when two rotations race.
        builder.HasIndex(k => k.Status).IsUnique().HasFilter("status = 'Active'").HasDatabaseName("ix_signing_keys_single_active");
    }
}
