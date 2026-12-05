using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Application.Checkout;

/// <summary>A checkout as just read: the session record and the platform cart and fulfillment options behind it.</summary>
/// <param name="RequestedCodes">The discount codes this request asked for, echoed back even when some were refused.</param>
internal sealed record CheckoutState(
    CheckoutSession Session, CanonicalCart Cart, IReadOnlyList<FulfillmentOption> Options, IReadOnlyList<string>? RequestedCodes = null);
