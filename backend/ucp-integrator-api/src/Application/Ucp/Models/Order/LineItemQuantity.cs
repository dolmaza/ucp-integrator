namespace UcpIntegrator.Application.Ucp.Models.Order;

/// <summary>A reference to an order line and how much of it an expectation, event or adjustment covers.</summary>
public sealed record LineItemQuantity(string Id, int Quantity);
