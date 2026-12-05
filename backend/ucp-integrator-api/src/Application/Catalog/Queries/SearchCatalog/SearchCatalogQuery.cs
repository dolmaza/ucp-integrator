using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Catalog.Queries.SearchCatalog;

public sealed record SearchCatalogQuery(UcpSession Ucp, CatalogSearchRequest Request);
