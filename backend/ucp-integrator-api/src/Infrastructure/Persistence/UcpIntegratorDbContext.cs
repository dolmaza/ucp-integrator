using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.Webhooks;
using UcpIntegrator.Domain.Payments;
using UcpIntegrator.Domain.Security;
using UcpIntegrator.Domain.Shipping;
using UcpIntegrator.Domain.SigningKeys;
using UcpIntegrator.Domain.Store;
using UcpIntegrator.Infrastructure.Connectors.Persistence;
using UcpIntegrator.Infrastructure.Identity;
using UcpIntegrator.Infrastructure.Identity.RefreshTokens;
using UcpIntegrator.Infrastructure.Linking;
using UcpIntegrator.Infrastructure.Messaging;
using UcpIntegrator.Infrastructure.Orders;
using UcpIntegrator.Infrastructure.Persistence.Configurations;
using UcpIntegrator.Infrastructure.Security.KeyVault;
using UcpIntegrator.Infrastructure.Shopping;
using UcpIntegrator.Infrastructure.Webhooks;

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

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    internal DbSet<StoredWebhookPayload> WebhookPayloads => Set<StoredWebhookPayload>();

    internal DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    internal DbSet<OrderPollCursor> OrderPollCursors => Set<OrderPollCursor>();

    public DbSet<IdentityLinkingSettings> IdentityLinkingSettings => Set<IdentityLinkingSettings>();

    public DbSet<OAuthClient> OAuthClients => Set<OAuthClient>();

    public DbSet<AuthorizationRequest> AuthorizationRequests => Set<AuthorizationRequest>();

    public DbSet<IdentityLink> IdentityLinks => Set<IdentityLink>();

    internal DbSet<OAuthToken> OAuthTokens => Set<OAuthToken>();

    internal DbSet<PhoneEvent> PhoneEvents => Set<PhoneEvent>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.UseAdminIdentityTableNames().ApplyConfigurationsFromAssembly(typeof(UcpIntegratorDbContext).Assembly);
    }
}
