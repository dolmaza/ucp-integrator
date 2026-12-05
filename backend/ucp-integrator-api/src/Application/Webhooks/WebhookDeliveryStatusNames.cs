using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Application.Webhooks;

/// <summary>How the admin API names delivery statuses.</summary>
public static class WebhookDeliveryStatusNames
{
    public static string ToWire(WebhookDeliveryStatus status) => status switch
    {
        WebhookDeliveryStatus.Pending => "pending",
        WebhookDeliveryStatus.Delivered => "delivered",
        _ => "dead_lettered",
    };

    public static bool TryParse(string value, out WebhookDeliveryStatus status)
    {
        (var ok, status) = value switch
        {
            "pending" => (true, WebhookDeliveryStatus.Pending),
            "delivered" => (true, WebhookDeliveryStatus.Delivered),
            "dead_lettered" => (true, WebhookDeliveryStatus.DeadLettered),
            _ => (false, default),
        };
        return ok;
    }
}
