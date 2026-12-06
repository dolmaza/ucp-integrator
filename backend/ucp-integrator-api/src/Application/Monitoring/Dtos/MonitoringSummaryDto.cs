namespace UcpIntegrator.Application.Monitoring.Dtos;

/// <summary>The monitoring dashboard: traffic, its breakdowns, the checkout funnel and the platform's health over a window.</summary>
public sealed record MonitoringSummaryDto(
    string Window,
    DateTimeOffset From,
    DateTimeOffset To,
    int BucketSeconds,
    TrafficTotalsDto Totals,
    IReadOnlyList<TrafficBucketDto> Series,
    IReadOnlyList<TrafficBreakdownDto> ByOperation,
    IReadOnlyList<TrafficBreakdownDto> ByTransport,
    IReadOnlyList<AgentTrafficDto> ByAgent,
    CheckoutFunnelDto Funnel,
    IReadOnlyList<ReasonCountDto> MandateRejections,
    IReadOnlyList<UpstreamOperationDto> Upstream,
    IReadOnlyList<UpstreamBucketDto> UpstreamSeries);

public sealed record TrafficTotalsDto(int Requests, int Refused, int Rejected, int Failed, double? P50Ms, double? P95Ms);

/// <param name="Start">The bucket's start; buckets without traffic are present with zeros.</param>
public sealed record TrafficBucketDto(DateTimeOffset Start, int Requests, int Rejected, int Failed, double? P95Ms);

/// <param name="Key">An operation (<c>complete_checkout</c>) or a transport (<c>rest</c>, <c>mcp</c>).</param>
public sealed record TrafficBreakdownDto(string Key, int Requests, int Refused, int Rejected, int Failed, double? P95Ms);

public sealed record AgentTrafficDto(string ProfileUrl, string? Name, int Requests, int Rejected, int Failed, double? P95Ms);

/// <summary>Checkout sessions started in the window and how far each got (ADR-0018).</summary>
/// <param name="Attempted">Complete Checkout was tried at least once.</param>
/// <param name="Escalated">Sent to a payment page for the buyer to finish.</param>
/// <param name="Failed">Attempted, not completed and not waiting on a payment page.</param>
public sealed record CheckoutFunnelDto(int Created, int Ready, int Attempted, int Escalated, int Completed, int Failed, int Canceled);

public sealed record ReasonCountDto(string Reason, int Count);

/// <param name="Operation">The connector operation, e.g. <c>cart.setLines</c>.</param>
/// <param name="PlatformErrors">Answers the platform gave as errors (not found, declined): the connector worked.</param>
/// <param name="Failures">No usable answer: transport or mapping failures.</param>
public sealed record UpstreamOperationDto(string Operation, int Calls, int PlatformErrors, int Failures, double? AverageMs, int? MaxMs);

public sealed record UpstreamBucketDto(DateTimeOffset Start, int Calls, int Failures, double? AverageMs);
