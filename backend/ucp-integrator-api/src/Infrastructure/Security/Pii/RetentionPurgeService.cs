using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Infrastructure.Security.Pii;

/// <summary>
/// Deletes what has outlived the policy's retention period (ADR-0007, default 90 days): connector test runs, which
/// hold platform payloads that may carry customer data, and ended checkout and cart sessions. Runs in the API until
/// the Worker arrives (PLAN Phase 6). Several instances purging at once only delete the same rows.
/// </summary>
internal sealed partial class RetentionPurgeService(
    NpgsqlDataSource dataSource, ISecurityPolicySource policies, IOptions<RetentionOptions> options, TimeProvider clock, ILogger<RetentionPurgeService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PurgeInterval, clock);
        do
        {
            try
            {
                await PurgeAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is NpgsqlException or TimeoutException)
            {
                LogFailed(logger, exception.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task<int> PurgeAsync(CancellationToken cancellationToken)
    {
        var policy = await policies.GetAsync(cancellationToken);
        var cutoff = clock.GetUtcNow() - TimeSpan.FromDays(policy.DataRetentionDays);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var runs = await connection.ExecuteAsync(new CommandDefinition(
            "delete from connector_test_runs where finished_at < @cutoff", new { cutoff }, cancellationToken: cancellationToken));
        var checkouts = await connection.ExecuteAsync(new CommandDefinition(
            "delete from checkout_sessions where updated_at < @cutoff and (status in ('Completed', 'Canceled') or expires_at < @cutoff)",
            new { cutoff },
            cancellationToken: cancellationToken));
        var carts = await connection.ExecuteAsync(new CommandDefinition(
            "delete from cart_sessions where updated_at < @cutoff and (status = 'Canceled' or expires_at < @cutoff)",
            new { cutoff },
            cancellationToken: cancellationToken));

        if (runs + checkouts + carts > 0)
        {
            LogPurged(logger, runs, checkouts, carts, policy.DataRetentionDays);
        }

        return runs + checkouts + carts;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Retention purge removed {TestRuns} test runs, {Checkouts} checkout sessions and {Carts} carts older than {Days} days")]
    private static partial void LogPurged(ILogger logger, int testRuns, int checkouts, int carts, int days);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Retention purge failed; it runs again next interval: {Detail}")]
    private static partial void LogFailed(ILogger logger, string detail);
}
