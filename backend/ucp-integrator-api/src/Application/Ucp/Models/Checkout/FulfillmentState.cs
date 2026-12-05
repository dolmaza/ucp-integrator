namespace UcpIntegrator.Application.Ucp.Models.Checkout;

public sealed record FulfillmentState(IReadOnlyList<FulfillmentMethod> Methods, IReadOnlyList<FulfillmentAvailableMethod> AvailableMethods);
