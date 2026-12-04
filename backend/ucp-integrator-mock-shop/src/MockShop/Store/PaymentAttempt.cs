using UcpIntegrator.MockShop.Orders;

namespace UcpIntegrator.MockShop.Store;

/// <param name="Result">success, redirect or failure.</param>
internal sealed record PaymentAttempt(string Result, Order Order, string? TransactionId, string? Message);
