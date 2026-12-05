namespace UcpIntegrator.Application.Ucp.Models.Common;

public sealed record UcpLineItemRequest(UcpItemRequest Item, int Quantity, string? Id = null);
