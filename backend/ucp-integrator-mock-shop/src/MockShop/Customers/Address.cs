namespace UcpIntegrator.MockShop.Customers;

internal sealed record Address(
    string Name,
    string Address1,
    string City,
    string Country,
    string? Phone = null,
    string? Address2 = null,
    string? State = null,
    string? District = null,
    string? Postcode = null,
    string? Landmark = null);
