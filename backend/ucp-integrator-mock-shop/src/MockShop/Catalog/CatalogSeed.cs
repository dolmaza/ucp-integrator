namespace UcpIntegrator.MockShop.Catalog;

internal static class CatalogSeed
{
    public static IEnumerable<Product> Products() =>
    [
        new()
        {
            Id = 101, Sku = "SAP-2021", Category = "wine", Price = 34.50m, RegularPrice = 39.00m, Stock = 24,
            Names = new Dictionary<string, string> { ["en"] = "Saperavi 2021", ["ka"] = "საფერავი 2021", ["ru"] = "Саперави 2021" },
            Description = "Dry red from Kakheti, aged in qvevri.",
        },
        new()
        {
            Id = 102, Sku = "KIN-2022", Category = "wine", Price = 29.90m, Stock = 18,
            Names = new Dictionary<string, string> { ["en"] = "Kindzmarauli", ["ka"] = "ქინძმარაული", ["ru"] = "Киндзмараули" },
            Description = "Naturally semi-sweet red.",
        },
        new()
        {
            Id = 103, Sku = "CHU-WAL", Category = "sweets", Price = 6.50m, Stock = 120,
            Names = new Dictionary<string, string> { ["en"] = "Churchkhela with walnuts", ["ka"] = "ჩურჩხელა ნიგვზით", ["ru"] = "Чурчхела с грецким орехом" },
            Description = "Walnuts threaded and dipped in thickened grape must.",
        },
        new()
        {
            Id = 104, Sku = "SVA-250", Category = "spices", Price = 8.00m, Stock = 60,
            Names = new Dictionary<string, string> { ["en"] = "Svanetian salt 250 g", ["ka"] = "სვანური მარილი 250 გ", ["ru"] = "Сванская соль 250 г" },
            Description = "Salt ground with blue fenugreek, coriander and garlic.",
        },
        new()
        {
            Id = 105, Sku = "SUL-1KG", Category = "dairy", Price = 22.00m, Stock = 0,
            Names = new Dictionary<string, string> { ["en"] = "Sulguni 1 kg", ["ka"] = "სულგუნი 1 კგ", ["ru"] = "Сулугуни 1 кг" },
            Description = "Brined Megrelian cheese.",
        },
        new()
        {
            Id = 106, Sku = "KHM-100", Category = "spices", Price = 4.75m, Stock = 80,
            Names = new Dictionary<string, string> { ["en"] = "Khmeli suneli 100 g", ["ka"] = "ხმელი სუნელი 100 გ", ["ru"] = "Хмели-сунели 100 г" },
            Description = "The classic Georgian spice blend.",
        },
    ];
}
