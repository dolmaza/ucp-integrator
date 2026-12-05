namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <summary>The discount extension's <c>discounts</c> object.</summary>
public sealed record UcpDiscounts
{
    public IReadOnlyList<string>? Codes { get; init; }

    public IReadOnlyList<UcpAppliedDiscount>? Applied { get; init; }
}
