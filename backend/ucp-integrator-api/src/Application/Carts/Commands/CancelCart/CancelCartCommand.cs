using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Carts.Commands.CancelCart;

public sealed record CancelCartCommand(UcpSession Ucp, string Id);
