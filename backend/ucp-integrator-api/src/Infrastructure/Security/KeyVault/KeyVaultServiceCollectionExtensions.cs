using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Infrastructure.Security.KeyVault;

internal static class KeyVaultServiceCollectionExtensions
{
    public static IServiceCollection AddKeyVault(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<KeyVaultOptions>()
            .Bind(configuration.GetSection(KeyVaultOptions.SectionName))
            .Validate<IHostEnvironment>(
                (o, env) => o.MasterKey is null ? env.IsDevelopment() : LocalKeyVault.IsValidMasterKey(o.MasterKey),
                $"{KeyVaultOptions.SectionName}:{nameof(KeyVaultOptions.MasterKey)} must be the base64 of 32 random bytes (required outside Development).")
            .ValidateOnStart();
        services.AddScoped<IKeyVault, LocalKeyVault>();
        return services;
    }
}
