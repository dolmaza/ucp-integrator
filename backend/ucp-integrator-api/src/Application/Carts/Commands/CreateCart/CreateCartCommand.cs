using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Carts.Commands.CreateCart;

public sealed record CreateCartCommand(UcpSession Ucp, CartRequest Request);
