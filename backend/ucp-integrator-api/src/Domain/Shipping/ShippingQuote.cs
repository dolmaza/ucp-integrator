namespace UcpIntegrator.Domain.Shipping;

public sealed record ShippingQuote(ShippingRate Rate, long PriceMinor);
