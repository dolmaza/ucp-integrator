namespace UcpIntegrator.Application.Ucp.Models.Checkout;

public sealed record FulfillmentRequest(IReadOnlyList<FulfillmentMethodRequest>? Methods = null);
