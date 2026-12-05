using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Catalog.Queries.LookupCatalog;

public sealed record LookupCatalogQuery(UcpSession Ucp, CatalogLookupRequest Request);
