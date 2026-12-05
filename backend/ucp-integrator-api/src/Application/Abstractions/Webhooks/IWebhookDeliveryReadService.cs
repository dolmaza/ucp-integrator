using UcpIntegrator.Application.Webhooks.Dtos;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Application.Abstractions.Webhooks;

public interface IWebhookDeliveryReadService
{
    Task<WebhookDeliveryPageDto> ListAsync(WebhookDeliveryStatus? status, int page, int pageSize, CancellationToken cancellationToken);

    Task<WebhookDeliveryDto?> GetAsync(Guid id, CancellationToken cancellationToken);
}
