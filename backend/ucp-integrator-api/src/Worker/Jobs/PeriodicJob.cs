namespace UcpIntegrator.Worker.Jobs;

/// <summary>
/// Runs <see cref="RunOnceAsync"/> on an interval, each run in a scope of its own. A run that reports more work waiting
/// is followed at once; a run that throws is logged, and the next comes on the interval, so a fault never stops the job.
/// </summary>
public abstract partial class PeriodicJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger logger) : BackgroundService
{
    protected abstract TimeSpan Interval { get; }

    /// <returns>Whether more work is waiting, so the next run should not wait for the interval.</returns>
    protected abstract Task<bool> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var more = false;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                more = await RunOnceAsync(scope.ServiceProvider, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogFailed(logger, GetType().Name, exception);
            }

            if (!more)
            {
                await Task.Delay(Interval, clock, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Job} failed; it runs again next interval")]
    private static partial void LogFailed(ILogger logger, string job, Exception exception);
}
