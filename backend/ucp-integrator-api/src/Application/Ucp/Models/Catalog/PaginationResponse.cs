namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record PaginationResponse(bool HasNextPage, string? Cursor = null);
