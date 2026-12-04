namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record CartLine(
    string ProductId,
    string Title,
    int Quantity,
    Money UnitPrice,
    Money LineTotal,
    string? Id = null,
    string? VariantId = null);
