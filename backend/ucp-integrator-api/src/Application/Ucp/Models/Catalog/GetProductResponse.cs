using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record GetProductResponse(UcpResponseMetadata Ucp, ProductView Product, IReadOnlyList<UcpMessage>? Messages = null);
