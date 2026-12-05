namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record PaginationRequest(string? Cursor = null, int? Limit = null);
