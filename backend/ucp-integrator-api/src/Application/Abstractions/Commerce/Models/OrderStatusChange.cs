namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record OrderStatusChange(string OrderRef, OrderStatus Status, DateTimeOffset ChangedAt);
