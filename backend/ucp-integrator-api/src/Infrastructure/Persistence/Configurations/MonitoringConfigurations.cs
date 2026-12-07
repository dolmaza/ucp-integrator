using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Infrastructure.Monitoring;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntryRow>
{
    public void Configure(EntityTypeBuilder<AuditEntryRow> builder)
    {
        builder.ToTable("audit_entries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.RequestId).HasMaxLength(200);
        builder.Property(e => e.Transport).HasMaxLength(8);
        builder.Property(e => e.Operation).HasMaxLength(64);
        builder.Property(e => e.Capability).HasMaxLength(128);
        builder.Property(e => e.AgentProfileUrl).HasMaxLength(2048);
        builder.Property(e => e.Outcome).HasMaxLength(16);
        builder.Property(e => e.ErrorCode).HasMaxLength(128);
        builder.Property(e => e.ResourceId).HasMaxLength(128);
        builder.Property(e => e.ResourceStatus).HasMaxLength(128);
        builder.Property(e => e.RequestMasked).HasColumnType("text");
        builder.Property(e => e.ResponseMasked).HasColumnType("text");
        builder.Property(e => e.RequestSealed).HasColumnType("text");
        builder.Property(e => e.ResponseSealed).HasColumnType("text");

        // Newest first is how the log is read and paged; the others are its filters.
        builder.HasIndex(e => new { e.OccurredAt, e.Id }).IsDescending(true, true);
        builder.HasIndex(e => new { e.Operation, e.OccurredAt });
        builder.HasIndex(e => new { e.AgentProfileUrl, e.OccurredAt });
        builder.HasIndex(e => e.RequestId);
        builder.HasIndex(e => e.ResourceId);
    }
}

internal sealed class AdminActionConfiguration : IEntityTypeConfiguration<AdminActionRow>
{
    public void Configure(EntityTypeBuilder<AdminActionRow> builder)
    {
        builder.ToTable("admin_actions");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.ClientAddress).HasMaxLength(64);
        builder.Property(a => a.Action).HasMaxLength(64);
        builder.Property(a => a.Target).HasMaxLength(512);
        builder.Property(a => a.Details).HasColumnType("jsonb");
        builder.Property(a => a.ErrorCode).HasMaxLength(128);
        builder.HasIndex(a => new { a.Action, a.Id });
        builder.HasIndex(a => a.AdminId);
    }
}

internal sealed class AuditRevealConfiguration : IEntityTypeConfiguration<AuditRevealRow>
{
    public void Configure(EntityTypeBuilder<AuditRevealRow> builder)
    {
        builder.ToTable("audit_reveals");
        builder.HasKey(r => r.Id);
        builder.HasIndex(r => r.EntryId);
        builder.HasIndex(r => r.RevealedAt);
    }
}

internal sealed class UpstreamCallStatConfiguration : IEntityTypeConfiguration<UpstreamCallStatRow>
{
    public void Configure(EntityTypeBuilder<UpstreamCallStatRow> builder)
    {
        builder.ToTable("upstream_call_stats");
        builder.HasKey(s => new { s.BucketStart, s.Operation });
        builder.Property(s => s.Operation).HasMaxLength(64);
    }
}
