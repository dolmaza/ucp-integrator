using UcpIntegrator.MockShop.Customers;

namespace UcpIntegrator.MockShop.Carts;

internal sealed class Cart
{
    public required string Token { get; init; }

    public required string Currency { get; init; }

    public List<CartItem> Items { get; } = [];

    public List<string> Coupons { get; } = [];

    public CartCustomer? Customer { get; set; }

    public Address? ShippingAddress { get; set; }

    public string? ShippingMethodId { get; set; }
}
