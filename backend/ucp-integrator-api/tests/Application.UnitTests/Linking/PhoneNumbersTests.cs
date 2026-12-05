using UcpIntegrator.Application.Linking;

namespace UcpIntegrator.Application.UnitTests.Linking;

public sealed class PhoneNumbersTests
{
    [Theory]
    [InlineData("+995 555 12 34 56", "+995555123456")]
    [InlineData("555123456", "+995555123456")]
    [InlineData("555 12-34-56", "+995555123456")]
    [InlineData("0555123456", "+995555123456")]
    [InlineData("995555123456", "+995555123456")]
    [InlineData("00995555123456", "+995555123456")]
    [InlineData("+1 (415) 555-0100", "+14155550100")]
    public void ANumber_IsReadAsE164(string input, string expected) => PhoneNumbers.Normalize(input).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("415 555 0100")]
    [InlineData("+995 55a 12 34 56")]
    [InlineData("995+555123456")]
    [InlineData("+0123456789")]
    public void NotANumber_IsRefused(string? input) => PhoneNumbers.Normalize(input).Should().BeNull();

    [Fact]
    public void AMaskedNumber_ShowsOnlyTheCountryAndTheLastTwoDigits()
    {
        var masked = PhoneNumbers.Mask("+995555123456");

        masked.Should().StartWith("+995").And.EndWith("56");
        masked.Should().NotContain("555").And.NotContain("1234");
    }
}
