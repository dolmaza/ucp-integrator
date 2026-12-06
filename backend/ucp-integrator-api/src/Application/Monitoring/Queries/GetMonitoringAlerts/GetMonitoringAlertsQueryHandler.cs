using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Monitoring.Queries.GetMonitoringAlerts;

/// <summary>What on the overview needs attention now, judged on the last 15 minutes (ADR-0018).</summary>
internal sealed class GetMonitoringAlertsQueryHandler(
    IMonitoringReadService reads, ISecurityPolicySource policies, IdentityLinkingSettingsProvider linking, IPhoneThrottle phones, TimeProvider clock)
    : IQueryHandler<GetMonitoringAlertsQuery, MonitoringAlertsDto>
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    public const double ErrorRateThreshold = 0.05;
    public const int MinRequests = 20;
    public const double UpstreamFailureThreshold = 0.10;
    public const int MinUpstreamCalls = 10;
    public const double SlowP95Ms = 2000;
    public const int MinRequestsForLatency = 10;

    /// <summary>The share of the hour's limit on sign-in texts at which the overview warns.</summary>
    public const double SmsBudgetWarning = 0.8;

    public async Task<Result<MonitoringAlertsDto>> HandleAsync(GetMonitoringAlertsQuery query, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var signals = await reads.GetAlertSignalsAsync(now - Window, cancellationToken);
        var policy = await policies.GetAsync(cancellationToken);
        var settings = await linking.CurrentAsync(cancellationToken);
        SmsBudget? sms = settings.Enabled
            ? new(await phones.CountAllAsync(PhoneEventKind.CodeSent, now - TimeSpan.FromHours(1), cancellationToken), settings.MaxSmsPerHour)
            : null;
        return new MonitoringAlertsDto(Judge(signals, policy.RequireSignedRequests, sms), (int)Window.TotalMinutes, now);
    }

    internal static IReadOnlyList<MonitoringAlertDto> Judge(AlertSignals s, bool requireSignedRequests, SmsBudget? sms = null)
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

        // Sign-in texts in the last hour against their limit: near it, someone may be spending the store's SMS credit;
        // at it, no shopper can sign in until the hour clears.
        if (sms is { } budget && budget.SentLastHour >= budget.Limit * SmsBudgetWarning)
        {
            alerts.Add(new("sms_budget", budget.SentLastHour >= budget.Limit ? "critical" : "warning", budget.SentLastHour, budget.Limit));
        }

        return alerts;
    }
}

/// <summary>Sign-in codes texted in the last hour, and the most the settings allow.</summary>
internal readonly record struct SmsBudget(int SentLastHour, int Limit);
