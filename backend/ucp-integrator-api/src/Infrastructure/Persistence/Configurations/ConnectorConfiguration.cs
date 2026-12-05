using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class ConnectorConfiguration : IEntityTypeConfiguration<Connector>
{
    public void Configure(EntityTypeBuilder<Connector> builder)
    {
        builder.ToTable("connectors");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasConversion(id => id.Value, value => new ConnectorId(value));
        builder.Property(c => c.Name).HasMaxLength(Connector.MaxNameLength);
        builder.Property(c => c.Revision).IsConcurrencyToken();
        builder.Property(c => c.CreatedAt);
        builder.Ignore(c => c.ActiveVersion);
        builder.Ignore(c => c.OpenDraft);
        builder.Ignore(c => c.DomainEvents);

        builder.HasMany(c => c.Versions).WithOne().HasForeignKey("ConnectorId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Versions).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_versions");
    }
}
