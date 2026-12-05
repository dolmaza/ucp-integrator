using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Orders.Commands.CancelStalePendingOrders;

namespace UcpIntegrator.Worker.Jobs;

/// <summary>Cancels pending orders left unpaid past their timeout, releasing the stock they hold (PLAN §3.3, step 7).</summary>
public sealed class PendingOrderSweep(IServiceScopeFactory scopes, IOptions<WorkerJobOptions> options, TimeProvider clock, ILogger<PendingOrderSweep> logger)
    : PeriodicJob(scopes, clock, logger)
{
    protected override TimeSpan Interval => options.Value.PendingOrderSweepInterval;

    protected override async Task<bool> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<ICommandHandler<CancelStalePendingOrdersCommand, int>>()
            .HandleAsync(new CancelStalePendingOrdersCommand(), cancellationToken);
        return false;
    }
}
