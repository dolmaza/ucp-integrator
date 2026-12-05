namespace UcpIntegrator.Application.Webhooks.Dtos;

/// <param name="Counts">How many deliveries are in each status, whatever the filter.</param>
public sealed record WebhookDeliveryPageDto(
    IReadOnlyList<WebhookDeliveryDto> Items, int Total, int Page, int PageSize, IReadOnlyDictionary<string, int> Counts);
