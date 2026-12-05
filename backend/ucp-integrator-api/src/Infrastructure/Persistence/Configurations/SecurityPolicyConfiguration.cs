using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Security;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class SecurityPolicyConfiguration : IEntityTypeConfiguration<SecurityPolicy>
{
    public void Configure(EntityTypeBuilder<SecurityPolicy> builder)
    {
        builder.ToTable("security_policies");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.NewAgentStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(p => p.Revision).IsConcurrencyToken();
        builder.Ignore(p => p.DataRetention);
        builder.Ignore(p => p.DomainEvents);
    }
}
