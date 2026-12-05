using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Catalog.Queries.GetProduct;

public sealed record GetProductQuery(UcpSession Ucp, GetProductRequest Request);
