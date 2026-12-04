namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record OrderChangesPage(IReadOnlyList<OrderStatusChange> Changes, string? NextCursor = null);
