namespace UcpIntegrator.Application.Orders.Commands.CancelStalePendingOrders;

/// <summary>Cancels orders that waited unpaid past <see cref="OrderOptions.PendingOrderTimeout"/>, releasing their stock.</summary>
public sealed record CancelStalePendingOrdersCommand;
