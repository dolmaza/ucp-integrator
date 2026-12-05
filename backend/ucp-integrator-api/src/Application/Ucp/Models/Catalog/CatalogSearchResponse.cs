using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record CatalogSearchResponse(
    UcpResponseMetadata Ucp, IReadOnlyList<ProductView> Products, PaginationResponse Pagination, IReadOnlyList<UcpMessage>? Messages = null);
