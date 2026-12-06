namespace UcpIntegrator.Application.Monitoring.Queries.GetMonitoringSummary;

/// <param name="Window"><c>1h</c>, <c>24h</c> (default) or <c>7d</c>.</param>
public sealed record GetMonitoringSummaryQuery(string? Window);
