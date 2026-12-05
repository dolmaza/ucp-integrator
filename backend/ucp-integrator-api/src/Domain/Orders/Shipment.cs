namespace UcpIntegrator.Domain.Orders;

/// <summary>How the order travels, when the platform says: the carrier and its tracking reference.</summary>
public sealed record Shipment(string? Carrier, string? TrackingNumber, string? TrackingUrl)
{
    public bool IsEmpty => Carrier is null && TrackingNumber is null && TrackingUrl is null;
}
