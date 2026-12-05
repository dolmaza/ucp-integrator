using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Carts.Queries.GetCart;

public sealed record GetCartQuery(UcpSession Ucp, string Id);
