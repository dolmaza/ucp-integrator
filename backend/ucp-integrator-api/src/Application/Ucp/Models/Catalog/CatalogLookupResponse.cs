using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record CatalogLookupResponse(UcpResponseMetadata Ucp, IReadOnlyList<ProductView> Products, IReadOnlyList<UcpMessage>? Messages = null);
