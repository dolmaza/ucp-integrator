using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class AgentConfiguration : IEntityTypeConfiguration<Agent>
{
    /// <summary>Activity columns the request path stamps directly; the aggregate does not own them.</summary>
    public const string LastSeenAt = "LastSeenAt";
    public const string LastAuthMethod = "LastAuthMethod";

    public void Configure(EntityTypeBuilder<Agent> builder)
    {
        builder.ToTable("agents");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasConversion(id => id.Value, value => new AgentId(value));
        builder.Property(a => a.ProfileUrl).HasMaxLength(Agent.MaxProfileUrlLength);
        builder.Property(a => a.Name).HasMaxLength(Agent.MaxNameLength);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(a => a.RegisteredByAdmin);
        builder.Property(a => a.CreatedAt);
        builder.Property(a => a.Revision).IsConcurrencyToken();
        builder.Property<DateTimeOffset?>(LastSeenAt);
        builder.Property<string?>(LastAuthMethod).HasMaxLength(16);
        builder.Ignore(a => a.DomainEvents);
        builder.HasIndex(a => a.ProfileUrl).IsUnique();

        builder.HasMany(a => a.ApiKeys).WithOne().HasForeignKey(k => k.AgentId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.ApiKeys).HasField("_apiKeys").UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
    }
}
