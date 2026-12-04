namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

/// <summary>An amount in the currency's minor unit (tetri for GEL) and its ISO 4217 code.</summary>
public sealed record Money(long AmountMinor, string Currency);
