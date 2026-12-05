using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Orders.Commands.PollOrderChanges;

namespace UcpIntegrator.Worker.Jobs;

/// <summary>The fallback for platform webhooks that never arrive: polls the platform's order changes (PLAN §3.8).</summary>
public sealed class OrderPolling(IServiceScopeFactory scopes, IOptions<WorkerJobOptions> options, TimeProvider clock, ILogger<OrderPolling> logger)
    : PeriodicJob(scopes, clock, logger)
{
    private const int FullPage = 20;

    protected override TimeSpan Interval => options.Value.OrderPollInterval;

    protected override async Task<bool> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var polled = await services.GetRequiredService<ICommandHandler<PollOrderChangesCommand, int>>()
            .HandleAsync(new PollOrderChangesCommand(), cancellationToken);
        return polled.IsSuccess && polled.Value >= FullPage;
    }
}
