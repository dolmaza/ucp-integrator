using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Abstractions.Email;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Infrastructure.Email;
using UcpIntegrator.Infrastructure.Sms;

namespace UcpIntegrator.Infrastructure.Linking;

internal static class LinkingServiceCollectionExtensions
{
    /// <summary>Identity linking (PLAN Phase 7): the OAuth server's stores, the phone throttle and the SMS sender.</summary>
    public static IServiceCollection AddIdentityLinking(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SmsOptions>(configuration.GetSection(SmsOptions.SectionName));
        services.AddScoped<IIdentityLinkingSettingsRepository, IdentityLinkingSettingsRepository>();
        services.AddScoped<IOAuthClientRepository, OAuthClientRepository>();
        services.AddScoped<IAuthorizationRequestRepository, AuthorizationRequestRepository>();
        services.AddScoped<IIdentityLinkRepository, IdentityLinkRepository>();
        services.AddScoped<IOAuthTokenStore, OAuthTokenStore>();
        services.AddScoped<IIdentityLinkReadService, IdentityLinkReadService>();
        services.AddSingleton<IPhoneThrottle, PhoneThrottle>();
        services.AddSingleton<ILinkingProtector, LinkingProtector>();

        services.AddHttpClient(BrevoSmsSender.ClientName, client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddScoped<BrevoSmsSender>();
        services.AddScoped<LoggingSmsSender>();
        services.AddScoped<ISmsSender>(sp =>
            sp.GetRequiredService<IOptions<SmsOptions>>().Value.Provider == SmsOptions.Log && sp.GetRequiredService<IHostEnvironment>().IsDevelopment()
                ? sp.GetRequiredService<LoggingSmsSender>()
                : sp.GetRequiredService<BrevoSmsSender>());
        services.AddScoped<BrevoEmailSender>();
        services.AddScoped<LoggingEmailSender>();
        services.AddScoped<IEmailSender>(sp =>
            sp.GetRequiredService<IOptions<SmsOptions>>().Value.Provider == SmsOptions.Log && sp.GetRequiredService<IHostEnvironment>().IsDevelopment()
                ? sp.GetRequiredService<LoggingEmailSender>()
                : sp.GetRequiredService<BrevoEmailSender>());
        return services;
    }
}
