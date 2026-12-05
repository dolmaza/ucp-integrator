using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Orders.Queries.GetOrder;

public sealed record GetOrderQuery(UcpSession Ucp, string Id);
