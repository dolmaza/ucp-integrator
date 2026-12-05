namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

public sealed record ApplyDiscountCodesInput(string CartRef, IReadOnlyList<string> Codes);
