namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

/// <summary>The carrier and tracking reference of a shipped order, as far as the platform records them.</summary>
public sealed record CanonicalShipment(string? Carrier = null, string? TrackingNumber = null, string? TrackingUrl = null);
