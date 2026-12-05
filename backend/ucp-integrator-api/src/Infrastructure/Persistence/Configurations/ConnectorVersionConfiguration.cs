using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Persistence;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class ConnectorVersionConfiguration : IEntityTypeConfiguration<ConnectorVersion>
{
    public void Configure(EntityTypeBuilder<ConnectorVersion> builder)
    {
        builder.ToTable("connector_versions");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property<ConnectorId>("ConnectorId").HasConversion(id => id.Value, value => new ConnectorId(value));
        builder.HasIndex("ConnectorId", nameof(ConnectorVersion.Number)).IsUnique();
        builder.Property(v => v.Number);
        builder.Property(v => v.BasedOn);
        builder.Property(v => v.CreatedAt);
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(v => v.Definition)
            .HasColumnType("jsonb")
            .HasConversion(
                definition => JsonSerializer.Serialize(definition, ConnectorJson.Options),
                json => JsonSerializer.Deserialize<ConnectorDefinition>(json, ConnectorJson.Options)!,
                new ValueComparer<ConnectorDefinition>(
                    (left, right) => ReferenceEquals(left, right),
                    definition => definition.GetHashCode(),
                    definition => definition));
        builder.Ignore(v => v.IsOpenDraft);
    }
}
