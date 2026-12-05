namespace UcpIntegrator.Domain.Orders;

/// <summary>Where an order stands for the agent that placed it, as far as the platform's status tells.</summary>
public enum OrderState
{
    /// <summary>Paid, or accepted for later payment, and not yet sent.</summary>
    Confirmed,
    Shipped,
    Delivered,
    Canceled,
    Refunded,
}
