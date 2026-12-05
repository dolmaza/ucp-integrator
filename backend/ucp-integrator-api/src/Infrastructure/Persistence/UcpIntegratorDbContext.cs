using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Shipping;
using UcpIntegrator.Domain.Store;
using UcpIntegrator.Infrastructure.Connectors.Persistence;
using UcpIntegrator.Infrastructure.Identity;
using UcpIntegrator.Infrastructure.Identity.RefreshTokens;
using UcpIntegrator.Infrastructure.Persistence.Configurations;
using UcpIntegrator.Infrastructure.Security.KeyVault;

namespace UcpIntegrator.Infrastructure.Persistence;

public sealed class UcpIntegratorDbContext(DbContextOptions<UcpIntegratorDbContext> options)
    : IdentityDbContext<AdminUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Connector> Connectors => Set<Connector>();

    public DbSet<CheckoutSession> CheckoutSessions => Set<CheckoutSession>();

    public DbSet<CartSession> CartSessions => Set<CartSession>();

    public DbSet<StoreSettings> StoreSettings => Set<StoreSettings>();

    public DbSet<ShippingRuleSet> ShippingRuleSets => Set<ShippingRuleSet>();

    internal DbSet<StoredTestRun> TestRuns => Set<StoredTestRun>();

    internal DbSet<VaultSecret> VaultSecrets => Set<VaultSecret>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.UseAdminIdentityTableNames().ApplyConfigurationsFromAssembly(typeof(UcpIntegratorDbContext).Assembly);
    }
}
