using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Domain.UnitTests.Linking;

public sealed class IdentityLinkingSettingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly OtpPolicy Otp = new(6, 300, 5, 60, 5);
    private static readonly TokenPolicy Tokens = new(60, 90);
    private const string Sender = "no-reply@shop.ge";

    [Fact]
    public void Defaults_AreOff()
    {
        var settings = IdentityLinkingSettings.Defaults();

        settings.Enabled.Should().BeFalse();
        settings.SmsSender.Should().BeNull();
    }

    [Theory]
    [InlineData("TestShop", true)]
    [InlineData("Shop 1", false)]
    [InlineData("TwelveLetter", false)]
    [InlineData("995555123456", true)]
    [InlineData("1234567890123456", false)]
    public void TheSender_IsElevenLettersOrFifteenDigits(string sender, bool valid) =>
        IdentityLinkingSettings.IsValidSender(sender).Should().Be(valid);

    [Fact]
    public void SwitchingOn_NeedsASender() =>
        IdentityLinkingSettings.Create(Now).Update(true, null, Sender, Otp, Tokens, true, Now).Error.Should().Be(IdentityLinkingErrors.SenderRequired);

    [Fact]
    public void SwitchingOn_NeedsAnEmailSender_ToConfirmFirstLinks()
    {
        var settings = IdentityLinkingSettings.Create(Now);

        settings.Update(true, "TestShop", null, Otp, Tokens, true, Now).Error.Should().Be(IdentityLinkingErrors.EmailSenderRequired);
        settings.Update(false, "TestShop", null, Otp, Tokens, true, Now).IsSuccess.Should().BeTrue("switched off, nothing is sent");
    }

    [Theory]
    [InlineData("no-reply@shop.ge", true)]
    [InlineData("shop@mail.example.com", true)]
    [InlineData("shop.ge", false)]
    [InlineData("a@b", false)]
    [InlineData("Shop <no-reply@shop.ge>", false)]
    [InlineData("a@shop.ge, b@shop.ge", false)]
    [InlineData("a@@shop.ge", false)]
    public void TheEmailSender_IsOnePlainAddress(string address, bool valid)
    {
        IdentityLinkingSettings.IsValidEmail(address).Should().Be(valid);
        IdentityLinkingSettings.Create(Now).Update(false, null, address, Otp, Tokens, true, Now).IsSuccess.Should().Be(valid);
    }

    [Theory]
    [InlineData(3, 300, 5, 60, 5)]
    [InlineData(6, 30, 5, 60, 5)]
    [InlineData(6, 300, 1, 60, 5)]
    [InlineData(6, 300, 5, 10, 5)]
    [InlineData(6, 300, 5, 60, 50)]
    public void AnOtpPolicyOutOfBounds_IsRefused(int length, int lifetime, int attempts, int cooldown, int perHour) =>
        IdentityLinkingSettings.Create(Now).Update(true, "TestShop", Sender, new OtpPolicy(length, lifetime, attempts, cooldown, perHour), Tokens, true, Now)
            .Error.Should().Be(IdentityLinkingErrors.OtpPolicyInvalid);

    [Fact]
    public void Texts_GoToGeorgiaOnly_AndAtMostTwoHundredAnHour_UnlessSetOtherwise()
    {
        var settings = IdentityLinkingSettings.Defaults();

        settings.MaxSmsPerHour.Should().Be(200);
        settings.AllowsCountry("+995555123456").Should().BeTrue();
        settings.AllowsCountry("+4915112345678").Should().BeFalse();
        settings.AllowsCountry("+882342000000").Should().BeFalse("premium ranges abroad are what SMS pumping aims at");
    }

    [Fact]
    public void TheCountries_AreSavedAsCallingCodes_WithOrWithoutThePlus()
    {
        var settings = IdentityLinkingSettings.Create(Now);

        settings.Update(true, "TestShop", Sender, Otp, Tokens, true, Now, new SmsLimits(500, ["+995", " 49 ", "995"])).IsSuccess.Should().BeTrue();

        settings.MaxSmsPerHour.Should().Be(500);
        settings.AllowedCountryCodes.Should().Equal("995", "49");
        settings.AllowsCountry("+4915112345678").Should().BeTrue();
        settings.Update(true, "TestShop", Sender, Otp, Tokens, true, Now).IsSuccess.Should().BeTrue();
        settings.AllowedCountryCodes.Should().Equal(["995", "49"], "limits left out stay as saved");
    }

    [Theory]
    [InlineData(5, "995")]
    [InlineData(20000, "995")]
    [InlineData(200, "")]
    [InlineData(200, "GE")]
    [InlineData(200, "0995")]
    [InlineData(200, "99512")]
    public void SmsLimitsOutOfBounds_AreRefused(int perHour, string country) =>
        IdentityLinkingSettings.Create(Now).Update(true, "TestShop", Sender, Otp, Tokens, true, Now, new SmsLimits(perHour, [country]))
            .Error.Should().Be(IdentityLinkingErrors.SmsLimitsInvalid);

    [Fact]
    public void Saving_MovesTheRevision()
    {
        var settings = IdentityLinkingSettings.Create(Now);

        settings.Update(true, "TestShop", Sender, Otp, Tokens, true, Now).IsSuccess.Should().BeTrue();

        settings.Revision.Should().Be(1);
        settings.EnsureRevision(0).Error.Should().Be(IdentityLinkingErrors.StaleSettings);
    }
}
