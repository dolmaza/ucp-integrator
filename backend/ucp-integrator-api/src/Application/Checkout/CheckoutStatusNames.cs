using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Application.Checkout;

internal static class CheckoutStatusNames
{
    public static string ToWire(CheckoutStatus status) => status switch
    {
        CheckoutStatus.Incomplete => "incomplete",
        CheckoutStatus.RequiresEscalation => "requires_escalation",
        CheckoutStatus.ReadyForComplete => "ready_for_complete",
        CheckoutStatus.CompleteInProgress => "complete_in_progress",
        CheckoutStatus.Completed => "completed",
        CheckoutStatus.Canceled => "canceled",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
