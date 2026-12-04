namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record AppliedDiscount(string Code, Money Amount, string? Title = null);
