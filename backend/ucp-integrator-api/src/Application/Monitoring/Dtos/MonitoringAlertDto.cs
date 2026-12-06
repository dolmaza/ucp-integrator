namespace UcpIntegrator.Application.Monitoring.Dtos;

/// <param name="Code">
/// <c>gateway_errors</c>, <c>upstream_failures</c>, <c>dead_letters</c>, <c>slow_responses</c>, <c>unsigned_requests</c>, or <c>sms_budget</c>
/// (the security policy lets unsigned requests in; it has no value or threshold).
/// </param>
/// <param name="Severity"><c>critical</c> or <c>warning</c>.</param>
/// <param name="Value">What was measured: a rate (0–1), a count or milliseconds, as the code implies.</param>
/// <param name="Threshold">The line it crossed, in the same unit.</param>
public sealed record MonitoringAlertDto(string Code, string Severity, double Value, double Threshold);

/// <param name="WindowMinutes">The span the rates and latency are judged over.</param>
public sealed record MonitoringAlertsDto(IReadOnlyList<MonitoringAlertDto> Alerts, int WindowMinutes, DateTimeOffset CheckedAt);
