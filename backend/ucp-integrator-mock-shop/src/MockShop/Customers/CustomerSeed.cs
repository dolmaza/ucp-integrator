namespace UcpIntegrator.MockShop.Customers;

internal static class CustomerSeed
{
    public static IEnumerable<Customer> Customers() =>
    [
        new()
        {
            Id = 501,
            Name = "Nino Beridze",
            Email = "nino@example.ge",
            Phone = "+995555123456",
            Addresses =
            [
                new("Nino Beridze", "12 Rustaveli Ave", "Tbilisi", "GE", Phone: "+995555123456", District: "Mtatsminda",
                    Postcode: "0108", Landmark: "Opposite the Opera House"),
            ],
            Cards = [new("pm_visa_4242", "visa", "4242", 12, 2029)],
        },
        new()
        {
            Id = 502,
            Name = "Ana Kapanadze",
            Email = "ana@example.ge",
            Phone = "+995555000444",
            Addresses = [],
            Cards = [new("pm_mc_5454", "mastercard", "5454", 6, 2030)],
        },

        // An account with no email address: identity linking cannot confirm it, so it cannot be linked.
        new()
        {
            Id = 503,
            Name = "Luka Giorgadze",
            Email = string.Empty,
            Phone = "+995555000333",
            Addresses = [],
            Cards = [],
        },
    ];
}
