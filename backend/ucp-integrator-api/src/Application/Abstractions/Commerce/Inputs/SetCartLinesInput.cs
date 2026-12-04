namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

/// <summary>Replaces the cart's lines with <paramref name="Lines"/>.</summary>
public sealed record SetCartLinesInput(string CartRef, IReadOnlyList<CartLineInput> Lines);
