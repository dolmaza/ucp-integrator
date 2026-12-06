namespace UcpIntegrator.Application.Monitoring.Queries.SearchAuditLog;

/// <param name="Text">A Request-Id, resource id or error code, matched exactly.</param>
/// <param name="Before">The cursor of the previous page.</param>
public sealed record SearchAuditLogQuery(
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Operation = null,
    string? Outcome = null,
    string? Transport = null,
    string? Agent = null,
    string? Text = null,
    string? Before = null,
    int Limit = 50);
