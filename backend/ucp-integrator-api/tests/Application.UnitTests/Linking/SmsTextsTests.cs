using UcpIntegrator.Application.Linking;

namespace UcpIntegrator.Application.UnitTests.Linking;

public sealed class SmsTextsTests
{
    [Fact]
    public void TheCodeText_NamesTheAgent_SoAShopperSeesWhatTheCodeIsFor()
    {
        SmsTexts.Otp("en", "TestShop", "Shopping Assistant", "123456", 5)
            .Should().Be("TestShop: 123456 is your code to link Shopping Assistant to your account. Valid 5 min. Do not share it.");
        SmsTexts.Otp("ka", "TestShop", "Shopping Assistant", "123456", 5).Should().Contain("123456").And.Contain("Shopping Assistant");
    }

    [Fact]
    public void ALongAgentName_IsCut_SoItCannotMultiplyTheTextsParts()
    {
        var text = SmsTexts.Otp("en", "TestShop", new string('A', 200), "123456", 5);

        text.Should().Contain(new string('A', SmsTexts.MaxAgentNameLength) + "…").And.NotContain(new string('A', SmsTexts.MaxAgentNameLength + 1));
    }

    [Fact]
    public void WithoutAnAgentName_TheTextIsThePlainOne() =>
        SmsTexts.Otp("en", "TestShop", " ", "123456", 5).Should().Be("TestShop: your code is 123456. Valid 5 min. Do not share it.");
}
