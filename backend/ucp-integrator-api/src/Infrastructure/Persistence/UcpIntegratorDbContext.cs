using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Infrastructure.Identity;
using UcpIntegrator.Infrastructure.Identity.RefreshTokens;
using UcpIntegrator.Infrastructure.Persistence.Configurations;

namespace UcpIntegrator.Infrastructure.Persistence;

public sealed class UcpIntegratorDbContext(DbContextOptions<UcpIntegratorDbContext> options)
    : IdentityDbContext<AdminUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.UseAdminIdentityTableNames().ApplyConfigurationsFromAssembly(typeof(UcpIntegratorDbContext).Assembly);
    }
}
