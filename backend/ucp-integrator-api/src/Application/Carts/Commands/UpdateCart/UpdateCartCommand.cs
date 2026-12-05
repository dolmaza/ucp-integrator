using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Carts.Commands.UpdateCart;

public sealed record UpdateCartCommand(UcpSession Ucp, string Id, CartRequest Request);
