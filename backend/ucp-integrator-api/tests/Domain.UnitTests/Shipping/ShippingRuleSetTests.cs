using UcpIntegrator.Domain.Shipping;

namespace UcpIntegrator.Domain.UnitTests.Shipping;

public sealed class ShippingRuleSetTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private static readonly ShippingRate Tbilisi = new("tbilisi", "Tbilisi courier", ShippingRateKind.Delivery, 500, ["Tbilisi"], FreeFromMinor: 10000);
    private static readonly ShippingRate Regions = new("regions", "Regions courier", ShippingRateKind.Delivery, 1000, []);
    private static readonly ShippingRate Pickup = new("vake", "Pickup in Vake", ShippingRateKind.Pickup, 0, [], PickupAddress: "Chavchavadze Ave 1");

    [Fact]
    public void Quote_OffersPickupsAlwaysAndDeliveriesWhereTheyServe()
    {
        var rules = ShippingRuleSet.Create("GEL", [Tbilisi, Regions, Pickup], Now).Value;

        rules.Quote("GEL", null, null, 3000).Select(q => q.Rate.Id).Should().Equal("vake");
        rules.Quote("GEL", " tbilisi ", null, 3000).Select(q => q.Rate.Id).Should().Equal("tbilisi", "regions", "vake");
        rules.Quote("GEL", "Batumi", "Adjara", 3000).Select(q => q.Rate.Id).Should().Equal("regions", "vake");
        rules.Quote("USD", "Tbilisi", null, 3000).Should().BeEmpty();
    }

    [Fact]
    public void Quote_MakesDeliveryFreeFromTheThreshold()
    {
        var rules = ShippingRuleSet.Create("GEL", [Tbilisi], Now).Value;

        rules.Quote("GEL", "Tbilisi", null, 9999).Single().PriceMinor.Should().Be(500);
        rules.Quote("GEL", "Tbilisi", null, 10000).Single().PriceMinor.Should().Be(0);
    }

    [Theory]
    [InlineData("Bad Id")]
    [InlineData("-dash")]
    [InlineData("")]
    public void Create_RejectsInvalidIds(string id) =>
        ShippingRuleSet.Create("GEL", [Tbilisi with { Id = id }], Now).Error.Should().Be(ShippingRuleErrors.IdInvalid);

    [Fact]
    public void Create_RejectsDuplicatesNegativeAmountsAndBadCurrency()
    {
        ShippingRuleSet.Create("GEL", [Tbilisi, Tbilisi], Now).Error.Should().Be(ShippingRuleErrors.DuplicateId);
        ShippingRuleSet.Create("GEL", [Tbilisi with { PriceMinor = -1 }], Now).Error.Should().Be(ShippingRuleErrors.AmountInvalid);
        ShippingRuleSet.Create("LARI", [Tbilisi], Now).Error.Should().Be(ShippingRuleErrors.CurrencyInvalid);
    }

    [Fact]
    public void Replace_ChecksTheRevision()
    {
        var rules = ShippingRuleSet.Create("GEL", [Tbilisi], Now).Value;

        rules.EnsureRevision(1).IsSuccess.Should().BeTrue();
        rules.Replace("gel", [Regions], Now).IsSuccess.Should().BeTrue();

        rules.Currency.Should().Be("GEL");
        rules.Revision.Should().Be(2);
        rules.EnsureRevision(1).Error.Should().Be(ShippingRuleErrors.StaleRevision);
    }
}
