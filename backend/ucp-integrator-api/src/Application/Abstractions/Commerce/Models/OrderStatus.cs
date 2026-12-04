namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public enum OrderStatus
{
    Pending,
    OnHold,
    Paid,
    Processing,
    Shipped,
    Completed,
    Cancelled,
    Refunded,
    Failed,
}
