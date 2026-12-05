using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Infrastructure.Caching;
using UcpIntegrator.Infrastructure.Connectors;
using UcpIntegrator.Infrastructure.Identity;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.ReadServices;
using UcpIntegrator.Infrastructure.Security;
using UcpIntegrator.Infrastructure.Security.KeyVault;
using UcpIntegrator.Infrastructure.Ucp;

namespace UcpIntegrator.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("ConnectionStrings:Database must be configured.");

        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<UcpIntegratorDbContext>(o => o
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention());
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        services.AddHostedService<DatabaseInitializer>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddHealthChecks().AddDbContextCheck<UcpIntegratorDbContext>("database");

        DapperConventions.Apply();
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));

        return services
            .AddAdminIdentity(configuration)
            .AddKeyVault(configuration)
            .AddAgentSecurity(configuration)
            .AddConnectors(configuration)
            .AddRedis(configuration)
            .AddUcp(configuration);
    }
}
