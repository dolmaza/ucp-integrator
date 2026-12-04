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
    ];
}
