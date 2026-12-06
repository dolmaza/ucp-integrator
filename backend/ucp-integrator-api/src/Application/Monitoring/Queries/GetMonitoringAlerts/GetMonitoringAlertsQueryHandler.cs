using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Monitoring.Queries.GetMonitoringAlerts;

/// <summary>What on the overview needs attention now, judged on the last 15 minutes (ADR-0018).</summary>
internal sealed class GetMonitoringAlertsQueryHandler(IMonitoringReadService reads, ISecurityPolicySource policies, TimeProvider clock)
    : IQueryHandler<GetMonitoringAlertsQuery, MonitoringAlertsDto>
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    public const double ErrorRateThreshold = 0.05;
    public const int MinRequests = 20;
    public const double UpstreamFailureThreshold = 0.10;
    public const int MinUpstreamCalls = 10;
    public const double SlowP95Ms = 2000;
    public const int MinRequestsForLatency = 10;

    public async Task<Result<MonitoringAlertsDto>> HandleAsync(GetMonitoringAlertsQuery query, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var signals = await reads.GetAlertSignalsAsync(now - Window, cancellationToken);
        var policy = await policies.GetAsync(cancellationToken);
        return new MonitoringAlertsDto(Judge(signals, policy.RequireSignedRequests), (int)Window.TotalMinutes, now);
    }

    internal static IReadOnlyList<MonitoringAlertDto> Judge(AlertSignals s, bool requireSignedRequests)
    {
        List<MonitoringAlertDto> alerts = [];
        if (s.Requests >= MinRequests && (double)s.Failed / s.Requests is var errorRate && errorRate > ErrorRateThreshold)
        {
            alerts.Add(new("gateway_errors", "critical", errorRate, ErrorRateThreshold));
        }

        if (s.UpstreamCalls >= MinUpstreamCalls && (double)s.UpstreamFailures / s.UpstreamCalls is var upstreamRate && upstreamRate > UpstreamFailureThreshold)
        {
            alerts.Add(new("upstream_failures", "critical", upstreamRate, UpstreamFailureThreshold));
        }

        if (s.DeadLetters > 0)
        {
            alerts.Add(new("dead_letters", "warning", s.DeadLetters, 0));
        }

        if (s.Requests >= MinRequestsForLatency && s.P95Ms is { } p95 && p95 > SlowP95Ms)
        {
            alerts.Add(new("slow_responses", "warning", p95, SlowP95Ms));
        }

        // A standing alert, not a measurement: while unsigned requests are let in, an agent is whoever it says it is.
        if (!requireSignedRequests)
        {
            alerts.Add(new("unsigned_requests", "warning", 0, 0));
        }

        return alerts;
    }
}
