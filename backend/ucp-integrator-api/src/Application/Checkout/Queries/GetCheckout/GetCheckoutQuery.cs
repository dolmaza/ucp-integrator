using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Checkout.Queries.GetCheckout;

public sealed record GetCheckoutQuery(UcpSession Ucp, string Id);
