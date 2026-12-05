namespace UcpIntegrator.Application.Webhooks.Queries.ListWebhookDeliveries;

/// <param name="Status">One of <c>pending</c>, <c>delivered</c>, <c>dead_lettered</c>; all when absent.</param>
public sealed record ListWebhookDeliveriesQuery(string? Status, int Page = 1, int PageSize = 25);
