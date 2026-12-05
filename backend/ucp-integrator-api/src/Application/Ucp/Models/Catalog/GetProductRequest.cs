using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record GetProductRequest(string Id, UcpContext? Context = null);
