using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Infrastructure.IntegrationTests.Security;
using UcpIntegrator.Infrastructure.Monitoring;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Monitoring;

[Collection(PostgresTestGroup.Name)]
public sealed class MonitoringReadServiceTests(PostgresDatabase database) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 30, 0, TimeSpan.Zero);

    public Task InitializeAsync() => database.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Summary_AddsUpTrafficFunnelMandatesAndUpstream()
    {
        var writer = new AuditLogWriter(new AuditLogQueue(), database.DataSource, TestPii.Create(), NullLogger<AuditLogWriter>.Instance);
        await writer.WriteAsync(
        [
            Call(Now.AddMinutes(-10), "create_checkout", "rest", AuditOutcomes.Success, 100),
            Call(Now.AddMinutes(-9), "create_checkout", "mcp", AuditOutcomes.Success, 200),
            Call(Now.AddMinutes(-8), "complete_checkout", "rest", AuditOutcomes.Refused, 300, "mandate_scope_mismatch"),
            Call(Now.AddMinutes(-7), "complete_checkout", "rest", AuditOutcomes.Failed, 400, "internal_error", status: 500),
            Call(Now.AddHours(-30), "create_checkout", "rest", AuditOutcomes.Success, 100),
        ], default);

        await using (var connection = await database.DataSource.OpenConnectionAsync())
        {
            const string insert = """
                insert into checkout_sessions (id, platform_cart_ref, currency, agent_profile_url, status, fulfillment_method, shipping_destination_id,
                    revision, created_at, updated_at, expires_at, ready_at, completion_started_at, escalated_at, completed_at)
                values (@id, 'cart', 'GEL', 'https://a.example/ucp', @status, 'Shipping', 'dest_1', 1, @at, @at, @at, @ready, @attempted, @escalated, @completed)
                """;
            var at = Now.AddMinutes(-20);
            await connection.ExecuteAsync(insert, new { id = "chk_open", status = "Incomplete", at, ready = (DateTimeOffset?)null, attempted = (DateTimeOffset?)null, escalated = (DateTimeOffset?)null, completed = (DateTimeOffset?)null });
            await connection.ExecuteAsync(insert, new { id = "chk_done", status = "Completed", at, ready = (DateTimeOffset?)at, attempted = (DateTimeOffset?)at, escalated = (DateTimeOffset?)at, completed = (DateTimeOffset?)at });
            await connection.ExecuteAsync(insert, new { id = "chk_failed", status = "ReadyForComplete", at, ready = (DateTimeOffset?)at, attempted = (DateTimeOffset?)at, escalated = (DateTimeOffset?)null, completed = (DateTimeOffset?)null });
        }

        // Two instances count calls into the same minute; their flushes add up.
        var clock = new FixedClock(Now.AddMinutes(-5));
        foreach (var (outcome, ms) in new[] { (UpstreamCallOutcome.Success, 100), (UpstreamCallOutcome.TransportError, 300) })
        {
            var recorder = new UpstreamCallRecorder(clock);
            recorder.Record("cart.get", outcome, TimeSpan.FromMilliseconds(ms));
            await new UpstreamStatsFlusher(recorder, database.DataSource, clock, NullLogger<UpstreamStatsFlusher>.Instance).FlushAsync(default);
        }

        var summary = await new MonitoringReadService(database.DataSource).GetSummaryAsync(MonitoringWindow.Day, Now, default);

        summary.Totals.Requests.Should().Be(4);
        summary.Totals.Refused.Should().Be(1);
        summary.Totals.Failed.Should().Be(1);
        summary.Totals.P50Ms.Should().Be(250);
        summary.Series.Should().HaveCount(48);
        summary.Series.Sum(b => b.Requests).Should().Be(4);
        summary.ByTransport.Select(t => (t.Key, t.Requests)).Should().Equal(("rest", 3), ("mcp", 1));
        summary.ByOperation.Single(o => o.Key == "complete_checkout").Failed.Should().Be(1);
        summary.ByAgent.Should().ContainSingle().Which.Requests.Should().Be(4);
        summary.Funnel.Should().Be(new Application.Monitoring.Dtos.CheckoutFunnelDto(3, 2, 2, 1, 1, 1, 0));
        summary.MandateRejections.Should().ContainSingle().Which.Should().Be(new Application.Monitoring.Dtos.ReasonCountDto("mandate_scope_mismatch", 1));
        var upstream = summary.Upstream.Should().ContainSingle().Subject;
        (upstream.Operation, upstream.Calls, upstream.Failures, upstream.AverageMs, upstream.MaxMs).Should().Be(("cart.get", 2, 1, 200.0, 300));

        var signals = await new MonitoringReadService(database.DataSource).GetAlertSignalsAsync(Now.AddMinutes(-15), default);
        (signals.Requests, signals.Failed, signals.UpstreamCalls, signals.UpstreamFailures).Should().Be((4, 1, 2, 1));
    }

    private static AuditRecord Call(DateTimeOffset at, string operation, string transport, string outcome, int ms, string? code = null, int status = 200) =>
        new(at, Guid.NewGuid().ToString(), transport, operation, "dev.ucp.shopping.checkout", "https://agent.example/profile", false, status, outcome,
            code, null, null, ms, ReadOnlyMemory<byte>.Empty, ReadOnlyMemory<byte>.Empty);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
