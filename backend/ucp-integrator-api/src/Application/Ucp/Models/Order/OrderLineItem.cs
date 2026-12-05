using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Order;

/// <param name="Status">Derived from the quantities: <c>processing</c>, <c>partial</c>, <c>fulfilled</c> or <c>removed</c>.</param>
public sealed record OrderLineItem(string Id, UcpItem Item, OrderLineQuantity Quantity, IReadOnlyList<UcpTotal> Totals, string Status);
