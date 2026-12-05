using System.Text.Json;
using UcpIntegrator.MockShop.Store;
using UcpIntegrator.MockShop.Webhooks;

namespace UcpIntegrator.MockShop;

internal static class ShopServiceCollectionExtensions
{
    public static IServiceCollection AddMockShop(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ShopOptions>(configuration.GetSection(ShopOptions.SectionName));
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ShopStore>();
        services.AddSingleton<ApiKeyFilter>();
        services.AddHttpClient();
        services.AddHostedService<WebhookDispatcher>();
        services.AddHealthChecks();
        return services;
    }
}
