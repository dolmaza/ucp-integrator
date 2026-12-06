using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Infrastructure.Caching;
using UcpIntegrator.Infrastructure.Connectors;
using UcpIntegrator.Infrastructure.Identity;
using UcpIntegrator.Infrastructure.Linking;
using UcpIntegrator.Infrastructure.Messaging;
using UcpIntegrator.Infrastructure.Monitoring;
using UcpIntegrator.Infrastructure.Orders;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.ReadServices;
using UcpIntegrator.Infrastructure.Security;
using UcpIntegrator.Infrastructure.Security.KeyVault;
using UcpIntegrator.Infrastructure.Security.Pii;
using UcpIntegrator.Infrastructure.Security.SigningKeys;
using UcpIntegrator.Infrastructure.Ucp;

namespace UcpIntegrator.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("ConnectionStrings:Database must be configured.");

        services.AddSingleton(TimeProvider.System);
        // One data source, so EF Core and the Dapper read services share one pool: two pools per process could
        // open twice "Maximum Pool Size" and run Postgres out of connections under load (docs/performance/baseline.md).
        DapperConventions.Apply();
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddDbContext<UcpIntegratorDbContext>((sp, o) => o
            .UseNpgsql(sp.GetRequiredService<NpgsqlDataSource>())
            .UseSnakeCaseNamingConvention());
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        services.AddScoped<DomainEventDispatcher>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddHealthChecks().AddDbContextCheck<UcpIntegratorDbContext>("database");

        return services
            .AddAdminIdentity(configuration)
            .AddKeyVault(configuration)
            .AddAgentSecurity(configuration)
            .AddConnectors(configuration)
            .AddRedis(configuration)
            .AddUcp(configuration)
            .AddOrders(configuration)
            .AddIdentityLinking(configuration)
            .AddMonitoring();
    }

    /// <summary>
    /// What the API does as it starts: migrate the database (when configured) and seed the admin, then make sure the
    /// gateway has a signing key. Only the API runs them; the Worker starts after it.
    /// </summary>
    public static IServiceCollection AddApiStartupTasks(this IServiceCollection services)
    {
        services.AddHostedService<DatabaseInitializer>();
        services.AddHostedService<SigningKeyBootstrapper>();
        return services;
    }

    /// <summary>
    /// The Worker's infrastructure (PLAN Phase 6): the RabbitMQ connection, the outbox relay and the message consumer,
    /// and the retention purge, which moved here from the API.
    /// </summary>
    public static IServiceCollection AddWorkerInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.AddSingleton<RabbitMqConnection>();
        services.AddHostedService<OutboxRelay>();
        services.AddHostedService<MessageConsumer>();
        services.AddHostedService<RetentionPurgeService>();
        services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq");
        return services;
    }
}
