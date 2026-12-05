using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Checkout.Commands.CreateCheckout;

public sealed record CreateCheckoutCommand(UcpSession Ucp, CheckoutRequest Request);
