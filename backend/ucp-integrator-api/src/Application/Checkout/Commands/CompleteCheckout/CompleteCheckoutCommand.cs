using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Checkout.Commands.CompleteCheckout;

/// <param name="PaymentReturnUrl">Where the platform's payment page sends the buyer back to: the gateway's return endpoint.</param>
public sealed record CompleteCheckoutCommand(UcpSession Ucp, string Id, CompleteCheckoutRequest Request, string PaymentReturnUrl);
