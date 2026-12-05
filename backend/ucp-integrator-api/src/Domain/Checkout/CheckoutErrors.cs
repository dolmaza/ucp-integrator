using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Checkout;

public static class CheckoutErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Checkout.NotFound", "This checkout session does not exist.");

    public static readonly Error AlreadyCanceled =
        Error.Conflict("Checkout.AlreadyCanceled", "This checkout session was canceled or has expired. Start a new one.");

    public static readonly Error AlreadyCompleted =
        Error.Conflict("Checkout.AlreadyCompleted", "This checkout session is completed and can no longer change.");

    public static readonly Error CompleteInProgress =
        Error.Conflict("Checkout.CompleteInProgress", "The order is being placed; the session cannot change until it finishes.");

    public static readonly Error OrderPlaced =
        Error.Conflict("Checkout.OrderPlaced", "The order is placed and waits for payment; only paying or canceling it remains.");

    public static readonly Error PaymentPending =
        Error.Conflict("Checkout.PaymentPending", "The buyer was sent to the store's payment page; that payment must finish or the checkout be canceled first.");

    public static readonly Error NotReadyForCompletion =
        Error.Conflict("Checkout.NotReadyForCompletion", "The checkout is not ready to complete.");

    public static readonly Error NotCompleting =
        Error.Conflict("Checkout.NotCompleting", "The checkout is not being completed.");

    public static readonly Error DestinationIdTooLong =
        Error.Validation("Checkout.DestinationIdTooLong", $"A destination id may be at most {CheckoutSession.MaxDestinationIdLength} characters.");

    public static readonly Error ChangedConcurrently =
        Error.Conflict("Checkout.ChangedConcurrently", "The checkout session changed while this request was handled. Retry it.");
}
