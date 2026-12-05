using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Infrastructure.Connectors.Persistence;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class StoredTestRunConfiguration : IEntityTypeConfiguration<StoredTestRun>
{
    public void Configure(EntityTypeBuilder<StoredTestRun> builder)
    {
        builder.ToTable("connector_test_runs");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Kind).HasMaxLength(16);
        // Sealed by PiiProtector: ciphertext, not JSON.
        builder.Property(r => r.Results).HasColumnType("text");
        builder.HasIndex(r => r.FinishedAt);
        builder.HasIndex(r => new { r.VersionId, r.StartedAt });
        builder.HasOne<ConnectorVersion>().WithMany().HasForeignKey(r => r.VersionId).OnDelete(DeleteBehavior.Cascade);
    }
}
