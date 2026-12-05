using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record CatalogLookupRequest(IReadOnlyList<string> Ids, UcpContext? Context = null);
