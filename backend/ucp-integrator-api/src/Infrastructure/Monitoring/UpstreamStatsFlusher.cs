using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>
/// Adds the counted connector calls to <c>upstream_call_stats</c> every ten seconds and once more on shutdown (ADR-0018).
/// Additive upserts, so the API and the Worker, and several of each, sum into the same buckets.
/// </summary>
internal sealed partial class UpstreamStatsFlusher(
    UpstreamCallRecorder recorder, NpgsqlDataSource dataSource, TimeProvider clock, ILogger<UpstreamStatsFlusher> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await FlushAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            using var last = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await FlushAsync(last.Token);
        }
    }

    internal async Task FlushAsync(CancellationToken cancellationToken)
    {
        var rows = recorder.Drain();
        if (rows.Count == 0)
        {
            return;
        }

        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                insert into upstream_call_stats as s (bucket_start, operation, calls, platform_errors, transport_errors, mapping_errors, total_ms, max_ms)
                values (@BucketStart, @Operation, @Calls, @PlatformErrors, @TransportErrors, @MappingErrors, @TotalMs, @MaxMs)
                on conflict (bucket_start, operation) do update set
                    calls = s.calls + excluded.calls,
                    platform_errors = s.platform_errors + excluded.platform_errors,
                    transport_errors = s.transport_errors + excluded.transport_errors,
                    mapping_errors = s.mapping_errors + excluded.mapping_errors,
                    total_ms = s.total_ms + excluded.total_ms,
                    max_ms = greatest(s.max_ms, excluded.max_ms)
                """,
                rows,
                cancellationToken: cancellationToken));
        }
        catch (Exception exception) when (exception is NpgsqlException or TimeoutException or OperationCanceledException)
        {
            recorder.Restore(rows);
            LogFailed(logger, rows.Count, exception.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not write {Count} upstream call buckets; they are kept for the next flush: {Detail}")]
    private static partial void LogFailed(ILogger logger, int count, string detail);
}
