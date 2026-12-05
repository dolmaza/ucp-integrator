using UcpIntegrator.MockShop.Carts;

namespace UcpIntegrator.MockShop.Orders;

internal sealed class Order
{
    public required int Id { get; init; }

    public required string Currency { get; init; }

    public required IReadOnlyList<CartItem> Items { get; init; }

    public required CartTotals Totals { get; init; }

    public int? CustomerId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>WooCommerce-style: pending, on-hold, processing, completed, cancelled, failed.</summary>
    public string Status { get; set; } = "pending";

    public string? PaymentMethod { get; set; }

    public string? TransactionId { get; set; }

    public Shipment? Shipment { get; set; }
}
