namespace UcpIntegrator.Application.Ucp.Models.Order;

/// <param name="Original">What the checkout ordered.</param>
/// <param name="Total">What is still on the order after cancellations.</param>
/// <param name="Fulfilled">What was sent so far.</param>
public sealed record OrderLineQuantity(int Original, int Total, int Fulfilled);
