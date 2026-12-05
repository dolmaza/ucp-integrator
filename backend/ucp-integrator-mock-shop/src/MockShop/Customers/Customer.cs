namespace UcpIntegrator.MockShop.Customers;

internal sealed class Customer
{
    public required int Id { get; init; }

    public required string Name { get; init; }

    public required string Email { get; init; }

    /// <summary>E.164.</summary>
    public required string Phone { get; init; }

    public required IReadOnlyList<Address> Addresses { get; init; }

    public required IReadOnlyList<SavedCard> Cards { get; init; }
}
