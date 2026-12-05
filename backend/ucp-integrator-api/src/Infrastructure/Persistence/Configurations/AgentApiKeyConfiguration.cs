using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class AgentApiKeyConfiguration : IEntityTypeConfiguration<AgentApiKey>
{
    public void Configure(EntityTypeBuilder<AgentApiKey> builder)
    {
        builder.ToTable("agent_api_keys");
        builder.HasKey(k => k.Id);
        builder.Property(k => k.Id).ValueGeneratedNever();
        builder.Property(k => k.AgentId).HasConversion(id => id.Value, value => new AgentId(value));
        builder.Property(k => k.Prefix).HasMaxLength(16);
        builder.Property(k => k.Hash).HasMaxLength(64);
        builder.Property(k => k.Label).HasMaxLength(AgentApiKey.MaxLabelLength);
        builder.Property(k => k.CreatedAt);
        builder.Ignore(k => k.IsActive);
        builder.HasIndex(k => k.Prefix).IsUnique();
    }
}
