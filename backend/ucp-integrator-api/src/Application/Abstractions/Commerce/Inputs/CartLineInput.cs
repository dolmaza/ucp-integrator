namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

public sealed record CartLineInput(string ProductId, int Quantity, string? VariantId = null);
