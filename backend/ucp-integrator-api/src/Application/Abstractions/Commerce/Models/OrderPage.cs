namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record OrderPage(IReadOnlyList<CanonicalOrder> Items, string? NextCursor = null);
