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
                (o, env) => o.MasterKey is null ? env.IsDevelopment() : MasterKeyRing.IsValid(o.MasterKey),
                $"{KeyVaultOptions.SectionName}:{nameof(KeyVaultOptions.MasterKey)} must be the base64 of 32 random bytes (required outside Development).")
            .Validate(
                o => o.PreviousKeys().All(MasterKeyRing.IsValid),
                $"Every entry of {KeyVaultOptions.SectionName}:{nameof(KeyVaultOptions.PreviousMasterKeys)} must be the base64 of 32 random bytes.")
            .ValidateOnStart();
        services.AddSingleton<MasterKeyRing>();
        services.AddScoped<VaultStore>();
        services.AddScoped<IKeyVault, LocalKeyVault>();
        services.AddScoped<IMasterKeyRotation, MasterKeyRotation>();
        return services;
    }
}
