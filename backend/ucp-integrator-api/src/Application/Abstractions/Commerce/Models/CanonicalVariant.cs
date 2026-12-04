namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record CanonicalVariant(string Id, string Title, bool Available, Money? Price = null, string? Sku = null);
