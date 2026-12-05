using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Application.Webhooks.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Application.Webhooks.Queries.ListWebhookDeliveries;

internal sealed class ListWebhookDeliveriesQueryHandler(IWebhookDeliveryReadService reads)
    : IQueryHandler<ListWebhookDeliveriesQuery, WebhookDeliveryPageDto>
{
    public const int MaxPageSize = 100;

    public async Task<Result<WebhookDeliveryPageDto>> HandleAsync(ListWebhookDeliveriesQuery query, CancellationToken cancellationToken)
    {
        WebhookDeliveryStatus? status = null;
        if (!string.IsNullOrEmpty(query.Status))
        {
            if (!WebhookDeliveryStatusNames.TryParse(query.Status, out var parsed))
            {
                return Error.Validation("Webhook.InvalidStatus", "Status is one of pending, delivered, dead_lettered.");
            }

            status = parsed;
        }

        return await reads.ListAsync(status, Math.Max(1, query.Page), Math.Clamp(query.PageSize, 1, MaxPageSize), cancellationToken);
    }
}
