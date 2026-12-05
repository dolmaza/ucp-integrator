namespace UcpIntegrator.Application.Ucp.Models.Order;

public sealed record OrderFulfillment(IReadOnlyList<OrderExpectation>? Expectations, IReadOnlyList<OrderFulfillmentEvent>? Events);
