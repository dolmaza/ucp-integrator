namespace UcpIntegrator.Application.Ucp.Models.Common;

public sealed record UcpLineItem(string Id, UcpItem Item, int Quantity, IReadOnlyList<UcpTotal> Totals);
