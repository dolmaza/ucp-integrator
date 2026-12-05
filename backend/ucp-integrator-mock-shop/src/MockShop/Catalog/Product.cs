namespace UcpIntegrator.MockShop.Catalog;

internal sealed class Product
{
    public required int Id { get; init; }

    public required string Sku { get; init; }

    /// <summary>By language: <c>en</c>, <c>ka</c>, <c>ru</c>.</summary>
    public required IReadOnlyDictionary<string, string> Names { get; init; }

    public required string Description { get; init; }

    /// <summary>Settable, so a test can make the price drift between a buyer's approval and the order.</summary>
    public required decimal Price { get; set; }

    public decimal? RegularPrice { get; init; }

    public required string Category { get; init; }

    public int Stock { get; set; }

    public string NameIn(string? language) => Names.GetValueOrDefault(language ?? "en") ?? Names["en"];
}
