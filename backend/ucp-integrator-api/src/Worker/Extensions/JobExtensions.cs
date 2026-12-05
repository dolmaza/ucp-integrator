using UcpIntegrator.Worker.Jobs;

namespace UcpIntegrator.Worker.Extensions;

public static class JobExtensions
{
    public static IServiceCollection AddWorkerJobs(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<WorkerJobOptions>(configuration.GetSection(WorkerJobOptions.SectionName));
        services.AddHostedService<WebhookRetrySweep>();
        services.AddHostedService<OrderPolling>();
        services.AddHostedService<PendingOrderSweep>();
        return services.AddLivenessCheck();
    }
}
