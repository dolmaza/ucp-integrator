namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public enum PaymentOutcomeStatus
{
    Paid,

    /// <summary>The shopper must finish on the platform's payment page (escalation).</summary>
    Redirect,

    /// <summary>Accepted for later collection, as with cash on delivery.</summary>
    Deferred,

    Failed,
}
