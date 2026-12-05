using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Checkout.Commands.UpdateCheckout;

public sealed record UpdateCheckoutCommand(UcpSession Ucp, string Id, CheckoutRequest Request);
