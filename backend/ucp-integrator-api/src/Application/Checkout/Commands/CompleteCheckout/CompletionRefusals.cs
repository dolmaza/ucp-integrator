using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Checkout.Commands.CompleteCheckout;

/// <summary>The messages Complete Checkout answers with when it does not complete.</summary>
internal static class CompletionRefusals
{
    public const string PaymentPath = "$.payment";

    public static UcpMessage Instrument(string content) =>
        UcpMessage.Error(UcpErrorCodes.PaymentInstrumentInvalid, content, UcpSeverity.Recoverable, PaymentPath);

    public static UcpMessage PaymentFailed(string? reason) =>
        UcpMessage.Error(
            UcpErrorCodes.PaymentFailed,
            reason is { Length: > 0 } ? $"The payment was declined: {reason}" : "The payment was declined. Try another payment method.",
            UcpSeverity.Recoverable,
            PaymentPath);

    public static UcpMessage PaymentPending() =>
        UcpMessage.Error(
            UcpErrorCodes.PaymentPending,
            "The order is placed. The buyer finishes paying on the store's payment page at continue_url.",
            UcpSeverity.RequiresBuyerReview,
            PaymentPath);

    public static UcpMessage Limit(string content) =>
        UcpMessage.Error(UcpErrorCodes.PaymentLimitExceeded, content, UcpSeverity.RequiresBuyerReview, PaymentPath);

    public static UcpMessage IdentityRequired() =>
        UcpMessage.Error(
            UcpErrorCodes.IdentityRequired, "A saved card can only pay for a buyer who linked their store account.", UcpSeverity.RequiresBuyerInput,
            PaymentPath);

    public static UcpMessage Mandate(Ap2Failure failure) =>
        UcpMessage.Error(failure.Code, failure.Message, UcpSeverity.Recoverable);

    public static readonly UcpMessage MandateRequired = UcpMessage.Error(
        Ap2ErrorCodes.MandateRequired, "AP2 is negotiated: complete with `ap2.checkout_mandate`, the buyer's signed approval of this checkout.",
        UcpSeverity.Recoverable);
}
