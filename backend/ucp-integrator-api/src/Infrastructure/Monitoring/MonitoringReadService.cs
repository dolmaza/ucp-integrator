using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring.Dtos;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>The dashboard's aggregates, from Postgres: audit entries, checkout sessions and upstream buckets (ADR-0018).</summary>
internal sealed class MonitoringReadService(NpgsqlDataSource dataSource) : IMonitoringReadService
{
    private const int TopAgents = 10;

    private const string TrafficColumns = """
        count(*)::int as requests,
        (count(*) filter (where outcome = 'refused'))::int as refused,
        (count(*) filter (where outcome = 'rejected'))::int as rejected,
        (count(*) filter (where outcome = 'failed'))::int as failed,
        percentile_cont(0.95) within group (order by duration_ms) as p95_ms
        """;

    private const string InWindow = "occurred_at >= @from and occurred_at < @to";

    public async Task<MonitoringSummaryDto> GetSummaryAsync(MonitoringWindow window, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Buckets are aligned to the bucket size, so a refresh a few seconds later lands on the same edges.
        var to = Align(now, window.Bucket) + window.Bucket;
        var from = to - window.Span;
        var args = new { from, to, bucket = window.Bucket };

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var totals = await connection.QuerySingleAsync<TotalsRow>(Command(
            $"""
            select {TrafficColumns}, percentile_cont(0.5) within group (order by duration_ms) as p50_ms
            from audit_entries where {InWindow}
            """, args, cancellationToken));

        var series = (await connection.QueryAsync<BucketRow>(Command(
            $"""
            select date_bin(@bucket, occurred_at, @from) as start, {TrafficColumns}
            from audit_entries where {InWindow}
            group by 1
            """, args, cancellationToken))).ToDictionary(b => b.Start);

        var byOperation = await connection.QueryAsync<BreakdownRow>(Command(
            $"select operation as key, {TrafficColumns} from audit_entries where {InWindow} group by 1 order by requests desc, key",
            args, cancellationToken));
        var byTransport = await connection.QueryAsync<BreakdownRow>(Command(
            $"select transport as key, {TrafficColumns} from audit_entries where {InWindow} group by 1 order by requests desc, key",
            args, cancellationToken));
        var byAgent = await connection.QueryAsync<AgentRow>(Command(
            $"""
            select t.profile_url, a.name, t.requests, t.rejected, t.failed, t.p95_ms
            from (
                select agent_profile_url as profile_url, {TrafficColumns}
                from audit_entries where {InWindow} and agent_profile_url is not null
                group by 1
                order by requests desc
                limit {TopAgents}
            ) t
            left join agents a on a.profile_url = t.profile_url
            order by t.requests desc, t.profile_url
            """, args, cancellationToken));

        var funnel = await connection.QuerySingleAsync<FunnelRow>(Command(
            """
            select count(*)::int as created,
                (count(*) filter (where ready_at is not null))::int as ready,
                (count(*) filter (where completion_started_at is not null))::int as attempted,
                (count(*) filter (where escalated_at is not null))::int as escalated,
                (count(*) filter (where completed_at is not null))::int as completed,
                (count(*) filter (where completion_started_at is not null and completed_at is null
                    and status not in ('RequiresEscalation', 'CompleteInProgress', 'Canceled')))::int as failed,
                (count(*) filter (where status = 'Canceled'))::int as canceled
            from checkout_sessions where created_at >= @from and created_at < @to
            """, args, cancellationToken));

        var mandates = await connection.QueryAsync<ReasonRow>(Command(
            $"""
            select error_code as reason, count(*)::int as count
            from audit_entries
            where {InWindow} and operation = 'complete_checkout' and error_code like 'mandate\_%'
            group by 1 order by count desc, reason
            """, args, cancellationToken));

        var upstream = await connection.QueryAsync<UpstreamRow>(Command(
            """
            select operation, sum(calls)::int as calls, sum(platform_errors)::int as platform_errors,
                sum(transport_errors + mapping_errors)::int as failures,
                sum(total_ms)::float8 / nullif(sum(calls), 0) as average_ms, max(max_ms) as max_ms
            from upstream_call_stats where bucket_start >= @from and bucket_start < @to
            group by 1 order by calls desc, operation
            """, args, cancellationToken));
        var upstreamSeries = (await connection.QueryAsync<UpstreamBucketRow>(Command(
            """
            select date_bin(@bucket, bucket_start, @from) as start, sum(calls)::int as calls,
                sum(transport_errors + mapping_errors)::int as failures, sum(total_ms)::float8 / nullif(sum(calls), 0) as average_ms
            from upstream_call_stats where bucket_start >= @from and bucket_start < @to
            group by 1
            """, args, cancellationToken))).ToDictionary(b => b.Start);

        var starts = Buckets(from, to, window.Bucket);
        return new MonitoringSummaryDto(
            window.Name,
            from,
            to,
            (int)window.Bucket.TotalSeconds,
            new TrafficTotalsDto(totals.Requests, totals.Refused, totals.Rejected, totals.Failed, Round(totals.P50Ms), Round(totals.P95Ms)),
            [.. starts.Select(s => series.TryGetValue(s, out var b)
                ? new TrafficBucketDto(s, b.Requests, b.Rejected, b.Failed, Round(b.P95Ms))
                : new TrafficBucketDto(s, 0, 0, 0, null))],
            [.. byOperation.Select(r => r.ToDto())],
            [.. byTransport.Select(r => r.ToDto())],
            [.. byAgent.Select(r => new AgentTrafficDto(r.ProfileUrl, r.Name, r.Requests, r.Rejected, r.Failed, Round(r.P95Ms)))],
            new CheckoutFunnelDto(funnel.Created, funnel.Ready, funnel.Attempted, funnel.Escalated, funnel.Completed, funnel.Failed, funnel.Canceled),
            [.. mandates.Select(m => new ReasonCountDto(m.Reason, m.Count))],
            [.. upstream.Select(u => new UpstreamOperationDto(u.Operation, u.Calls, u.PlatformErrors, u.Failures, Round(u.AverageMs), u.MaxMs))],
            [.. starts.Select(s => upstreamSeries.TryGetValue(s, out var u)
                ? new UpstreamBucketDto(s, u.Calls, u.Failures, Round(u.AverageMs))
                : new UpstreamBucketDto(s, 0, 0, null))]);
    }

    public async Task<AlertSignals> GetAlertSignalsAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleAsync<SignalRow>(Command(
            """
            select
                (select count(*)::int from audit_entries where occurred_at >= @since) as requests,
                (select count(*)::int from audit_entries where occurred_at >= @since and outcome = 'failed') as failed,
                (select percentile_cont(0.95) within group (order by duration_ms) from audit_entries where occurred_at >= @since) as p95_ms,
                (select coalesce(sum(calls), 0)::int from upstream_call_stats where bucket_start >= @bucketSince) as upstream_calls,
                (select coalesce(sum(transport_errors + mapping_errors), 0)::int from upstream_call_stats where bucket_start >= @bucketSince) as upstream_failures,
                (select count(*)::int from webhook_deliveries where status = 'DeadLettered') as dead_letters
            """,
            new { since, bucketSince = Align(since, TimeSpan.FromMinutes(1)) },
            cancellationToken));
        return new AlertSignals(row.Requests, row.Failed, Round(row.P95Ms), row.UpstreamCalls, row.UpstreamFailures, row.DeadLetters);
    }

    private static CommandDefinition Command(string sql, object args, CancellationToken cancellationToken) =>
        new(sql, args, cancellationToken: cancellationToken);

    private static DateTimeOffset Align(DateTimeOffset at, TimeSpan bucket) =>
        new(at.UtcTicks - (at.UtcTicks % bucket.Ticks), TimeSpan.Zero);

    private static List<DateTimeOffset> Buckets(DateTimeOffset from, DateTimeOffset to, TimeSpan bucket)
    {
        List<DateTimeOffset> starts = [];
        for (var start = from; start < to; start += bucket)
        {
            starts.Add(start);
        }

        return starts;
    }

    private static double? Round(double? value) => value is { } v ? Math.Round(v, 1) : null;

    private sealed class TotalsRow
    {
        public int Requests { get; init; }

        public int Refused { get; init; }

        public int Rejected { get; init; }

        public int Failed { get; init; }

        public double? P50Ms { get; init; }

        public double? P95Ms { get; init; }
    }

    private sealed class BucketRow
    {
        public DateTimeOffset Start { get; init; }

        public int Requests { get; init; }

        public int Refused { get; init; }

        public int Rejected { get; init; }

        public int Failed { get; init; }

        public double? P95Ms { get; init; }
    }

    private sealed class BreakdownRow
    {
        public string Key { get; init; } = string.Empty;

        public int Requests { get; init; }

        public int Refused { get; init; }

        public int Rejected { get; init; }

        public int Failed { get; init; }

        public double? P95Ms { get; init; }

        public TrafficBreakdownDto ToDto() => new(Key, Requests, Refused, Rejected, Failed, Round(P95Ms));
    }

    private sealed class AgentRow
    {
        public string ProfileUrl { get; init; } = string.Empty;

        public string? Name { get; init; }

        public int Requests { get; init; }

        public int Rejected { get; init; }

        public int Failed { get; init; }

        public double? P95Ms { get; init; }
    }

    private sealed class UpstreamBucketRow
    {
        public DateTimeOffset Start { get; init; }

        public int Calls { get; init; }

        public int Failures { get; init; }

        public double? AverageMs { get; init; }
    }

    private sealed class SignalRow
    {
        public int Requests { get; init; }

        public int Failed { get; init; }

        public double? P95Ms { get; init; }

        public int UpstreamCalls { get; init; }

        public int UpstreamFailures { get; init; }

        public int DeadLetters { get; init; }
    }

    private sealed class FunnelRow
    {
        public int Created { get; init; }

        public int Ready { get; init; }

        public int Attempted { get; init; }

        public int Escalated { get; init; }

        public int Completed { get; init; }

        public int Failed { get; init; }

        public int Canceled { get; init; }
    }

    private sealed class ReasonRow
    {
        public string Reason { get; init; } = string.Empty;

        public int Count { get; init; }
    }

    private sealed class UpstreamRow
    {
        public string Operation { get; init; } = string.Empty;

        public int Calls { get; init; }

        public int PlatformErrors { get; init; }

        public int Failures { get; init; }

        public double? AverageMs { get; init; }

        public int? MaxMs { get; init; }
    }
}
