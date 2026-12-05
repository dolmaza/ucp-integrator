using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Domain.UnitTests.Linking;

public sealed class IdentityLinkingSettingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly OtpPolicy Otp = new(6, 300, 5, 60, 5);
    private static readonly TokenPolicy Tokens = new(60, 90);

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
        IdentityLinkingSettings.Create(Now).Update(true, null, Otp, Tokens, true, Now).Error.Should().Be(IdentityLinkingErrors.SenderRequired);

    [Theory]
    [InlineData(3, 300, 5, 60, 5)]
    [InlineData(6, 30, 5, 60, 5)]
    [InlineData(6, 300, 1, 60, 5)]
    [InlineData(6, 300, 5, 10, 5)]
    [InlineData(6, 300, 5, 60, 50)]
    public void AnOtpPolicyOutOfBounds_IsRefused(int length, int lifetime, int attempts, int cooldown, int perHour) =>
        IdentityLinkingSettings.Create(Now).Update(true, "TestShop", new OtpPolicy(length, lifetime, attempts, cooldown, perHour), Tokens, true, Now)
            .Error.Should().Be(IdentityLinkingErrors.OtpPolicyInvalid);

    [Fact]
    public void Saving_MovesTheRevision()
    {
        var settings = IdentityLinkingSettings.Create(Now);

        settings.Update(true, "TestShop", Otp, Tokens, true, Now).IsSuccess.Should().BeTrue();

        settings.Revision.Should().Be(1);
        settings.EnsureRevision(0).Error.Should().Be(IdentityLinkingErrors.StaleSettings);
    }
}
