using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Infrastructure.Security.Pii;

/// <summary>
/// Deletes what has outlived the policy's retention period (ADR-0007, default 90 days): connector test runs, which
/// hold platform payloads that may carry customer data, ended checkout and cart sessions, orders untouched since, and
/// webhook events that are done with (their bodies carry addresses). Published outbox messages go after a week.
/// Runs in the Worker. Several instances purging at once only delete the same rows.
/// </summary>
internal sealed partial class RetentionPurgeService(
    NpgsqlDataSource dataSource, ISecurityPolicySource policies, IOptions<RetentionOptions> options, TimeProvider clock, ILogger<RetentionPurgeService> logger)
    : BackgroundService
{
    private static readonly TimeSpan PublishedOutboxRetention = TimeSpan.FromDays(7);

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

        var orders = await connection.ExecuteAsync(new CommandDefinition(
            "delete from orders where updated_at < @cutoff", new { cutoff }, cancellationToken: cancellationToken));
        var webhooks = await connection.ExecuteAsync(new CommandDefinition(
            "delete from webhook_deliveries where created_at < @cutoff and status <> 'Pending'", new { cutoff }, cancellationToken: cancellationToken));
        await connection.ExecuteAsync(new CommandDefinition(
            "delete from outbox_messages where published_at < @published",
            new { published = clock.GetUtcNow() - PublishedOutboxRetention },
            cancellationToken: cancellationToken));

        var total = runs + checkouts + carts + orders + webhooks;
        if (total > 0)
        {
            LogPurged(logger, runs, checkouts, carts, orders, webhooks, policy.DataRetentionDays);
        }

        return total;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Retention purge removed {TestRuns} test runs, {Checkouts} checkout sessions, {Carts} carts, {Orders} orders and {Webhooks} webhook events older than {Days} days")]
    private static partial void LogPurged(ILogger logger, int testRuns, int checkouts, int carts, int orders, int webhooks, int days);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Retention purge failed; it runs again next interval: {Detail}")]
    private static partial void LogFailed(ILogger logger, string detail);
}
