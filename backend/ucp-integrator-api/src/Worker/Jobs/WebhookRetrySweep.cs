using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Webhooks;
using UcpIntegrator.Application.Webhooks.Commands.DeliverWebhook;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Worker.Jobs;

/// <summary>Takes the webhook events whose next attempt is due (a retry, a replay, or a first attempt that died) and sends them.</summary>
public sealed class WebhookRetrySweep(
    IServiceScopeFactory scopes, IOptions<WorkerJobOptions> options, IOptions<WebhookOptions> webhooks, TimeProvider clock, ILogger<WebhookRetrySweep> logger)
    : PeriodicJob(scopes, clock, logger)
{
    private readonly IServiceScopeFactory _scopes = scopes;
    private readonly TimeProvider _clock = clock;

    protected override TimeSpan Interval => options.Value.WebhookSweepInterval;

    protected override async Task<bool> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var due = await services.GetRequiredService<IWebhookDeliveryRepository>()
            .ClaimDueAsync(_clock.GetUtcNow(), webhooks.Value.AttemptLease, options.Value.WebhookSweepBatchSize, cancellationToken);

        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken }, async (id, ct) =>
        {
            // One scope per delivery: each attempt saves on its own, so one failure never undoes another.
            await using var scope = _scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ICommandHandler<DeliverWebhookCommand>>()
                .HandleAsync(new DeliverWebhookCommand(id.Value), ct);
        });

        return due.Count == options.Value.WebhookSweepBatchSize;
    }
}
