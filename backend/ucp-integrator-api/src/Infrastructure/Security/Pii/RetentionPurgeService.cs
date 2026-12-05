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
/// webhook events that are done with (their bodies carry addresses), revoked identity links, and audit entries. Finished sign-ins,
/// phone throttle events and dead tokens go after a day. Published outbox messages go after a week.
/// Runs in the Worker. Several instances purging at once only delete the same rows.
/// </summary>
internal sealed partial class RetentionPurgeService(
    NpgsqlDataSource dataSource, ISecurityPolicySource policies, IOptions<RetentionOptions> options, TimeProvider clock, ILogger<RetentionPurgeService> logger)
    : BackgroundService
{
    private static readonly TimeSpan PublishedOutboxRetention = TimeSpan.FromDays(7);

    /// <summary>Reveals of audit entries are kept at least this long, whatever the retention period.</summary>
    public const int MinRevealRetentionDays = 365;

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

        // Identity linking: finished sign-ins after a day (they hold a sealed phone while open), phone throttle events
        // after a day, tokens a day past expiry or revocation, and links revoked longer ago than the retention period.
        var dayAgo = clock.GetUtcNow() - TimeSpan.FromDays(1);
        var signIns = await connection.ExecuteAsync(new CommandDefinition(
            "delete from oauth_authorization_requests where expires_at < @dayAgo", new { dayAgo }, cancellationToken: cancellationToken));
        await connection.ExecuteAsync(new CommandDefinition(
            "delete from phone_events where at < @dayAgo", new { dayAgo }, cancellationToken: cancellationToken));
        await connection.ExecuteAsync(new CommandDefinition(
            "delete from oauth_tokens where expires_at < @dayAgo or revoked_at < @dayAgo", new { dayAgo }, cancellationToken: cancellationToken));
        var links = await connection.ExecuteAsync(new CommandDefinition(
            "delete from identity_links where revoked_at < @cutoff", new { cutoff }, cancellationToken: cancellationToken));

        // Monitoring (ADR-0018): audit entries and upstream buckets with the rest; the record of who revealed an entry
        // holds no personal data and is kept at least a year, so the account of who looked outlives what they saw.
        var audit = await connection.ExecuteAsync(new CommandDefinition(
            "delete from audit_entries where occurred_at < @cutoff", new { cutoff }, cancellationToken: cancellationToken));
        await connection.ExecuteAsync(new CommandDefinition(
            "delete from upstream_call_stats where bucket_start < @cutoff", new { cutoff }, cancellationToken: cancellationToken));
        var revealCutoff = clock.GetUtcNow() - TimeSpan.FromDays(Math.Max(policy.DataRetentionDays, MinRevealRetentionDays));
        await connection.ExecuteAsync(new CommandDefinition(
            "delete from audit_reveals where revealed_at < @revealCutoff", new { revealCutoff }, cancellationToken: cancellationToken));

        var total = runs + checkouts + carts + orders + webhooks + signIns + links + audit;
        if (total > 0)
        {
            LogPurged(logger, runs, checkouts, carts, orders, webhooks, signIns, links, audit, policy.DataRetentionDays);
        }

        return total;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Retention purge removed {TestRuns} test runs, {Checkouts} checkout sessions, {Carts} carts, {Orders} orders, {Webhooks} webhook events, {SignIns} sign-ins, {Links} revoked links and {Audit} audit entries older than {Days} days")]
    private static partial void LogPurged(
        ILogger logger, int testRuns, int checkouts, int carts, int orders, int webhooks, int signIns, int links, int audit, int days);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Retention purge failed; it runs again next interval: {Detail}")]
    private static partial void LogFailed(ILogger logger, string detail);
}
