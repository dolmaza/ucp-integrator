using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Infrastructure.Security.KeyVault;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class VaultSecretConfiguration : IEntityTypeConfiguration<VaultSecret>
{
    public void Configure(EntityTypeBuilder<VaultSecret> builder)
    {
        builder.ToTable("vault_secrets");
        builder.HasKey(s => s.Name);
        builder.Property(s => s.Name).HasMaxLength(64);
        builder.Property(s => s.KeyId).HasMaxLength(16);
        builder.Property(s => s.AllowedHosts).HasColumnType("text[]").HasDefaultValueSql("'{}'");
    }
}
