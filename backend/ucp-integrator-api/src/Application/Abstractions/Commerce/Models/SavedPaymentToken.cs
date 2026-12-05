namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

/// <summary>A card the platform's PSP keeps; the integrator only ever holds its reference (ADR-0006).</summary>
public sealed record SavedPaymentToken(string Ref, string? Brand = null, string? Last4 = null, int? ExpiryMonth = null, int? ExpiryYear = null);
