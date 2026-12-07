using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Infrastructure.Monitoring;

internal static class MonitoringServiceCollectionExtensions
{
    /// <summary>
    /// The audit log and upstream health (ADR-0018), for the API and the Worker alike: the Worker's connector calls (order
    /// polling) count toward upstream health; only the API records audit entries.
    /// </summary>
    public static IServiceCollection AddMonitoring(this IServiceCollection services)
    {
        services.AddSingleton<AuditLogQueue>();
        services.AddSingleton<AuditLogWriter>();
        services.AddHostedService(sp => sp.GetRequiredService<AuditLogWriter>());
        services.AddSingleton<IAuditLog, AuditLog>();
        services.AddScoped<ICompletionAudit, CompletionAudit>();
        services.AddSingleton<IAdminActionLog, AdminActionLog>();
        services.AddSingleton<UpstreamCallRecorder>();
        services.AddSingleton<IUpstreamCallRecorder>(sp => sp.GetRequiredService<UpstreamCallRecorder>());
        services.AddHostedService<UpstreamStatsFlusher>();
        services.AddScoped<IMonitoringReadService, MonitoringReadService>();
        services.AddScoped<IAuditReadService, AuditReadService>();
        services.AddScoped<IAuditRevealer, AuditRevealer>();
        services.AddScoped<Application.Abstractions.Privacy.IShopperData, Privacy.ShopperData>();
        return services;
    }
}
