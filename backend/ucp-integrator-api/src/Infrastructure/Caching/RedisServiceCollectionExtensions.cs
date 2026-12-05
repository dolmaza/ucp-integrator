using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using UcpIntegrator.Application.Abstractions.Caching;
using UcpIntegrator.Application.Abstractions.Idempotency;
using UcpIntegrator.Infrastructure.Idempotency;

namespace UcpIntegrator.Infrastructure.Caching;

internal static class RedisServiceCollectionExtensions
{
    public static IServiceCollection AddRedis(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RedisOptions>(configuration.GetSection(RedisOptions.SectionName));
        services.AddSingleton<IConnectionMultiplexer>(provider =>
        {
            var config = ConfigurationOptions.Parse(provider.GetRequiredService<IOptions<RedisOptions>>().Value.ConnectionString);
            config.AbortOnConnectFail = false;
            config.ConnectTimeout = 2000;
            config.SyncTimeout = 1000;
            config.AsyncTimeout = 1000;
            return ConnectionMultiplexer.Connect(config);
        });
        services.AddSingleton<ICacheStore, RedisCacheStore>();
        services.AddSingleton<IIdempotencyStore, RedisIdempotencyStore>();
        services.AddHealthChecks().AddCheck<RedisHealthCheck>("redis");
        return services;
    }
}
