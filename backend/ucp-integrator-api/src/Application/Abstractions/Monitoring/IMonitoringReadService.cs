using UcpIntegrator.Application.Monitoring.Dtos;

namespace UcpIntegrator.Application.Abstractions.Monitoring;

public interface IMonitoringReadService
{
    Task<MonitoringSummaryDto> GetSummaryAsync(MonitoringWindow window, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The figures the overview alerts are judged on, over the given span ending now.</summary>
    Task<AlertSignals> GetAlertSignalsAsync(DateTimeOffset since, CancellationToken cancellationToken);
}

/// <param name="Requests">UCP operations in the span.</param>
/// <param name="Failed">Of those, the ones that ended in a 5xx.</param>
/// <param name="P95Ms">95th-percentile duration, null without traffic.</param>
/// <param name="UpstreamCalls">Live connector calls in the span.</param>
/// <param name="UpstreamFailures">Of those, the ones without a usable answer (transport or mapping).</param>
/// <param name="DeadLetters">Order webhooks that gave up and wait for a replay, of any age.</param>
public sealed record AlertSignals(int Requests, int Failed, double? P95Ms, int UpstreamCalls, int UpstreamFailures, int DeadLetters);
