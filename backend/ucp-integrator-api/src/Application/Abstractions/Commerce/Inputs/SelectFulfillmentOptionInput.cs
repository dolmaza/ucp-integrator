using UcpIntegrator.Application.Abstractions.Commerce.Models;

namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

/// <param name="Title">Set when the option comes from the integrator's fallback shipping rules (PLAN §3.6).</param>
/// <param name="Price">
/// Set with <paramref name="Title"/>: the fee the platform must add as the cart's shipping line, since it has no
/// quote of its own for this option.
/// </param>
public sealed record SelectFulfillmentOptionInput(string CartRef, string OptionId, string? Title = null, Money? Price = null);
