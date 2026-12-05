using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Payments;
using UcpIntegrator.Domain.Security;
using UcpIntegrator.Domain.Shipping;
using UcpIntegrator.Domain.SigningKeys;
using UcpIntegrator.Domain.Store;
using UcpIntegrator.Infrastructure.Connectors.Persistence;
using UcpIntegrator.Infrastructure.Identity;
using UcpIntegrator.Infrastructure.Identity.RefreshTokens;
using UcpIntegrator.Infrastructure.Persistence.Configurations;
using UcpIntegrator.Infrastructure.Security.KeyVault;
using UcpIntegrator.Infrastructure.Shopping;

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

    public DbSet<Agent> Agents => Set<Agent>();

    public DbSet<SigningKey> SigningKeys => Set<SigningKey>();

    public DbSet<SecurityPolicy> SecurityPolicies => Set<SecurityPolicy>();

    public DbSet<PaymentSettings> PaymentSettings => Set<PaymentSettings>();

    internal DbSet<StoredTestRun> TestRuns => Set<StoredTestRun>();

    internal DbSet<StoredOrderSnapshot> OrderSnapshots => Set<StoredOrderSnapshot>();

    internal DbSet<VaultSecret> VaultSecrets => Set<VaultSecret>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.UseAdminIdentityTableNames().ApplyConfigurationsFromAssembly(typeof(UcpIntegratorDbContext).Assembly);
    }
}
