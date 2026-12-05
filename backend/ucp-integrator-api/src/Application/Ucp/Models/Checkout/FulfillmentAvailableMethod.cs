namespace UcpIntegrator.Application.Ucp.Models.Checkout;

public sealed record FulfillmentAvailableMethod(string Type, IReadOnlyList<string> LineItemIds);
