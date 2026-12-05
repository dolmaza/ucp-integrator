using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.SigningKeys;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Security;
using UcpIntegrator.Domain.SigningKeys;
using UcpIntegrator.Infrastructure.Agents;
using UcpIntegrator.Infrastructure.Security.Pii;
using UcpIntegrator.Infrastructure.Security.Signatures;
using UcpIntegrator.Infrastructure.Security.SigningKeys;

namespace UcpIntegrator.Infrastructure.Security;

internal static class SecurityServiceCollectionExtensions
{
    /// <summary>Agent authentication, the agent registry, the gateway's signing keys, and PII protection (PLAN Phase 4).</summary>
    public static IServiceCollection AddAgentSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SigningKeyOptions>(configuration.GetSection(SigningKeyOptions.SectionName));
        services.Configure<RetentionOptions>(configuration.GetSection(RetentionOptions.SectionName));

        services.AddSingleton<IJwkSignatureVerifier, JwkSignatureVerifier>();
        services.AddSingleton<PiiProtector>();

        services.AddScoped<VaultSigningKeyMaterial>();
        services.AddScoped<ISigningKeyMaterial>(sp => sp.GetRequiredService<VaultSigningKeyMaterial>());
        services.AddSingleton<ISigningKeyProvider, SigningKeyProvider>();
        services.AddScoped<ISigningKeyRepository, SigningKeyRepository>();
        services.AddScoped<ISigningKeyReadService, SigningKeyReadService>();

        services.AddScoped<ISecurityPolicyRepository, SecurityPolicyRepository>();
        services.AddSingleton<ISecurityPolicySource, SecurityPolicySource>();

        services.AddScoped<IAgentRepository, AgentRepository>();
        services.AddScoped<IAgentReadService, AgentReadService>();
        services.AddSingleton<IAgentDirectory, AgentDirectory>();
        services.AddSingleton<IAgentRateLimiter, RedisAgentRateLimiter>();

        // After DatabaseInitializer, which AddInfrastructure registers first: the key needs the migrated schema.
        services.AddHostedService<SigningKeyBootstrapper>();
        services.AddHostedService<RetentionPurgeService>();
        return services;
    }
}
