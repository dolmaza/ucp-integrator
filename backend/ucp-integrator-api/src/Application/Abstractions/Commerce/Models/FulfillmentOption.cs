namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

/// <param name="Estimate">Free text such as "1–2 days", as the platform words it.</param>
public sealed record FulfillmentOption(string Id, string Title, FulfillmentKind Kind, Money Price, string? Estimate = null);
