using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace UcpIntegrator.Application.Monitoring;

/// <summary>
/// The gateway's business metrics (ADR-0018), exported over OTLP for Grafana when an endpoint is configured. The in-app
/// dashboard does not read them; it reads Postgres, which every deployment has.
/// </summary>
public static class GatewayMetrics
{
    public const string MeterName = "UcpIntegrator";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> Requests = Meter.CreateCounter<long>(
        "ucp.requests", "{request}", "UCP operations handled, by operation, capability, transport, agent and outcome.");

    private static readonly Histogram<double> RequestDuration = Meter.CreateHistogram<double>(
        "ucp.request.duration", "s", "How long a UCP operation took inside the gateway.",
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.025, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10] });

    private static readonly Counter<long> UpstreamCalls = Meter.CreateCounter<long>(
        "ucp.upstream.calls", "{call}", "Live connector calls to the platform, by operation and outcome.");

    private static readonly Histogram<double> UpstreamDuration = Meter.CreateHistogram<double>(
        "ucp.upstream.duration", "s", "How long the platform took to answer a connector call.",
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.025, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10] });

    private static readonly Counter<long> CheckoutOutcomes = Meter.CreateCounter<long>(
        "ucp.checkout.outcomes", "{checkout}", "Checkout milestones: created, completed, escalated, failed.");

    private static readonly Counter<long> MandateRejections = Meter.CreateCounter<long>(
        "ucp.mandate.rejections", "{rejection}", "Complete Checkout calls refused over the AP2 mandate, by reason.");

    private static readonly Counter<long> AuditDropped = Meter.CreateCounter<long>(
        "ucp.audit.dropped", "{entry}", "Audit entries dropped because the write queue was full.");

    private static readonly Counter<long> UnsignedResponses = Meter.CreateCounter<long>(
        "ucp.responses.unsigned", "{response}", "UCP responses sent without a signature, by reason: no_key or error.");

    private static readonly Counter<long> RateLimitBypassed = Meter.CreateCounter<long>(
        "ucp.rate_limit.bypassed", "{request}", "Requests admitted without the per-agent rate limit because its store was unreachable.");

    /// <summary>
    /// The per-agent limiter failed open (ADR-0012): the request was admitted unlimited because Redis did not answer.
    /// Counted so an outage that removes throttling raises an alert (security review L6).
    /// </summary>
    public static void RecordRateLimitBypassed() => RateLimitBypassed.Add(1);

    /// <summary>A response left unsigned: no signing key is active (<c>no_key</c>), or signing failed (<c>error</c>).</summary>
    public static void RecordUnsignedResponse(string reason) => UnsignedResponses.Add(1, new KeyValuePair<string, object?>("ucp.reason", reason));

    public static void RecordRequest(string operation, string capability, string transport, string agent, string outcome, int status, TimeSpan duration)
    {
        var tags = new TagList
        {
            { "ucp.operation", operation },
            { "ucp.capability", capability },
            { "ucp.transport", transport },
            { "ucp.agent", agent },
            { "ucp.outcome", outcome },
            { "http.response.status_code", status },
        };
        Requests.Add(1, tags);
        RequestDuration.Record(duration.TotalSeconds, tags);
    }

    public static void RecordUpstream(string operation, string outcome, TimeSpan duration)
    {
        var tags = new TagList { { "connector.operation", operation }, { "ucp.outcome", outcome } };
        UpstreamCalls.Add(1, tags);
        UpstreamDuration.Record(duration.TotalSeconds, tags);
    }

    public static void RecordCheckoutOutcome(string outcome) => CheckoutOutcomes.Add(1, new KeyValuePair<string, object?>("ucp.checkout.outcome", outcome));

    public static void RecordMandateRejection(string reason) => MandateRejections.Add(1, new KeyValuePair<string, object?>("ucp.reason", reason));

    public static void RecordAuditDropped() => AuditDropped.Add(1);
}
