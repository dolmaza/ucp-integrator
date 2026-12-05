namespace UcpIntegrator.MockShop.Orders;

internal sealed record OrderChange(long Sequence, int OrderId, string Status, DateTimeOffset ChangedAt);
