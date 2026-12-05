namespace UcpIntegrator.Domain.Checkout;

/// <summary>The UCP checkout lifecycle (checkout/index.md, Status Values).</summary>
public enum CheckoutStatus
{
    Incomplete,
    RequiresEscalation,
    ReadyForComplete,
    CompleteInProgress,
    Completed,
    Canceled,
}
