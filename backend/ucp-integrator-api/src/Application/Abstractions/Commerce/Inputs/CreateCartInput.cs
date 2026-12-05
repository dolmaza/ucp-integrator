namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

public sealed record CreateCartInput(string Currency, string? Locale = null);
