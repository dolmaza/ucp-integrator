using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Checkout.Commands.CancelCheckout;

public sealed record CancelCheckoutCommand(UcpSession Ucp, string Id);
