namespace UcpIntegrator.MockShop.Carts;

internal sealed record ShippingMethod(string Id, string Name, string Type, decimal Cost, string Eta);
