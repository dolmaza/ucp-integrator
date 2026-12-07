using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Domain.UnitTests.Payments;

public sealed class PaymentSettingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly SavedCardPolicy Off = new(false, 0, 0, []);
    private static readonly SavedCardPolicy On = new(true, 20_000, 50_000, ["Wine"]);

    private static WalletHandler Wallet() =>
        WalletHandler.Create("com.google.pay", "2026-01-11", "https://pay.google.com/spec", "https://pay.google.com/schema.json", """{"merchant_id":"m"}""").Value;

    [Fact]
    public void Defaults_OfferTheHostedPageAndCashOnDelivery()
    {
        var settings = PaymentSettings.Defaults();

        Enum.GetValues<PaymentPath>().Where(settings.IsEnabled).Should().BeEquivalentTo([PaymentPath.HostedPage, PaymentPath.CashOnDelivery]);
    }

    [Fact]
    public void AMandate_IsNeededForASavedCardAlways_AndForTheOtherPathsWhenTheStoreSaysSo()
    {
        var settings = PaymentSettings.Create(Now);
        Enum.GetValues<PaymentPath>().Where(settings.RequiresMandate).Should().BeEquivalentTo([PaymentPath.SavedToken]);

        settings.Update(true, true, false, null, Off, false, "admin", Now, [PaymentPath.CashOnDelivery, PaymentPath.WalletToken]).IsSuccess.Should().BeTrue();
        Enum.GetValues<PaymentPath>().Where(settings.RequiresMandate).Should()
            .BeEquivalentTo([PaymentPath.SavedToken, PaymentPath.CashOnDelivery, PaymentPath.WalletToken]);

        // A save that does not mention the rule keeps it; an empty list lifts it.
        settings.Update(true, true, false, null, Off, false, "admin", Now).IsSuccess.Should().BeTrue();
        settings.RequiresMandate(PaymentPath.CashOnDelivery).Should().BeTrue();
        settings.Update(true, true, false, null, Off, false, "admin", Now, []).IsSuccess.Should().BeTrue();
        Enum.GetValues<PaymentPath>().Where(settings.RequiresMandate).Should().BeEquivalentTo([PaymentPath.SavedToken]);
    }

    [Fact]
    public void AWallet_NeedsItsHandlerDescribed()
    {
        var settings = PaymentSettings.Create(Now);

        settings.Update(true, true, true, null, Off, false, "admin", Now).Error.Should().Be(PaymentSettingsErrors.WalletHandlerRequired);
        settings.Update(true, true, true, Wallet(), Off, false, "admin", Now).IsSuccess.Should().BeTrue();
        settings.IsEnabled(PaymentPath.WalletToken).Should().BeTrue();
    }

    [Fact]
    public void SavedCards_NeedTheLiabilityAcceptedOnce()
    {
        var settings = PaymentSettings.Create(Now);

        settings.Update(true, true, false, null, On, false, "admin", Now).Error.Should().Be(PaymentSettingsErrors.LiabilityNotAccepted);
        settings.Update(true, true, false, null, On, true, "admin-1", Now).IsSuccess.Should().BeTrue();
        settings.Update(true, true, false, null, On, false, "admin-2", Now.AddDays(1)).IsSuccess.Should().BeTrue();

        settings.IsEnabled(PaymentPath.SavedToken).Should().BeTrue();
        settings.LiabilityAcceptedBy.Should().Be("admin-1");
        settings.LiabilityAcceptedAt.Should().Be(Now);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(100, 50)]
    public void SavedCards_NeedSensibleLimits(long perOrder, long perDay) =>
        PaymentSettings.Create(Now).Update(true, true, false, null, new SavedCardPolicy(true, perOrder, perDay, []), true, "admin", Now)
            .Error.Should().Be(PaymentSettingsErrors.SavedCardLimitsInvalid);

    [Fact]
    public void Categories_LimitWhatASavedCardPaysFor()
    {
        var settings = PaymentSettings.Create(Now);
        settings.Update(true, true, false, null, On, true, "admin", Now);

        settings.AllowsCategories(["wine", "Wine "]).Should().BeTrue();
        settings.AllowsCategories(["Wine", "Cheese"]).Should().BeFalse();
        settings.AllowsCategories([null]).Should().BeFalse();
    }

    [Theory]
    [InlineData("google pay", "2026-01-11", "https://a.test/s", "{}")]
    [InlineData("com.google.pay", "v1", "https://a.test/s", "{}")]
    [InlineData("com.google.pay", "2026-01-11", "http://a.test/s", "{}")]
    [InlineData("com.google.pay", "2026-01-11", "https://a.test/s", "[1]")]
    public void WalletHandler_RefusesWhatAgentsCouldNotUse(string name, string version, string url, string config) =>
        WalletHandler.Create(name, version, url, url, config).IsFailure.Should().BeTrue();
}
