using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Application.Webhooks.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Application.Webhooks.Queries.GetWebhookDelivery;

internal sealed class GetWebhookDeliveryQueryHandler(IWebhookDeliveryReadService reads) : IQueryHandler<GetWebhookDeliveryQuery, WebhookDeliveryDto>
{
    public async Task<Result<WebhookDeliveryDto>> HandleAsync(GetWebhookDeliveryQuery query, CancellationToken cancellationToken) =>
        await reads.GetAsync(query.DeliveryId, cancellationToken) is { } dto ? dto : WebhookErrors.NotFound;
}
