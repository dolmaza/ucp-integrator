using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Domain.UnitTests.Linking;

public sealed class AuthorizationRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(5);

    private static AuthorizationRequest Start()
    {
        var client = OAuthClient.Register(AgentId.New(), "Assistant", ["https://assistant.test/cb"], false, null, Now).Value;
        return AuthorizationRequest.Start(client, "https://assistant.test/cb", [LinkingScopes.CheckoutManage], "state", new string('a', 43), "en", "binding", Now);
    }

    private static AuthorizationRequest WithCode(string otpHash = "otp")
    {
        var request = Start();
        request.CodeSent("phone", "sealed", "+995 •••", otpHash, OtpLifetime, Cooldown, Now).IsSuccess.Should().BeTrue();
        return request;
    }

    [Fact]
    public void ASignIn_BelongsToTheBrowserThatStartedIt()
    {
        var request = Start();

        request.IsBoundTo("binding").Should().BeTrue();
        request.IsBoundTo("other").Should().BeFalse();
    }

    [Fact]
    public void AnotherCode_ForTheSamePhone_WaitsForTheCooldown()
    {
        var request = WithCode();

        request.CanSendCode("phone", Cooldown, Now.AddSeconds(30)).Error.Should().Be(LinkingFlowErrors.ResendTooSoon);
        request.CanSendCode("phone", Cooldown, Now.AddSeconds(60)).IsSuccess.Should().BeTrue();
        request.CanSendCode("other-phone", Cooldown, Now.AddSeconds(1)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void OneSignIn_SendsAtMostFiveCodes()
    {
        var request = Start();
        for (var i = 0; i < AuthorizationRequest.MaxCodesPerRequest; i++)
        {
            request.CodeSent("phone" + i, "sealed", "masked", "otp", OtpLifetime, Cooldown, Now).IsSuccess.Should().BeTrue();
        }

        request.CanSendCode("another", Cooldown, Now).Error.Should().Be(LinkingFlowErrors.TooManyCodes);
    }

    [Fact]
    public void ACodeNotDelivered_CannotBeUsed_AndAnotherMayBeSentAtOnce_ButStillCounts()
    {
        var request = WithCode();
        request.CodeNotDelivered(Now);

        request.Status.Should().Be(AuthorizationRequestStatus.AwaitingPhone);
        request.VerifyCode("otp", maxAttempts: 5, Now).IsFailure.Should().BeTrue();
        request.CanSendCode("phone", Cooldown, Now).IsSuccess.Should().BeTrue();
        request.OtpSends.Should().Be(1);
    }

    [Fact]
    public void WrongCodes_EndTheSignIn_AtTheLimit()
    {
        var request = WithCode();

        request.VerifyCode("wrong", maxAttempts: 3, Now).Error.Should().Be(LinkingFlowErrors.CodeWrong);
        request.VerifyCode("wrong", maxAttempts: 3, Now).Error.Should().Be(LinkingFlowErrors.CodeWrong);
        request.VerifyCode("wrong", maxAttempts: 3, Now).Error.Should().Be(LinkingFlowErrors.TooManyAttempts);
        request.Status.Should().Be(AuthorizationRequestStatus.Failed);
        request.VerifyCode("otp", maxAttempts: 3, Now).IsFailure.Should().BeTrue();
    }

    [Fact]
    public void AnExpiredCode_IsRefused() =>
        WithCode().VerifyCode("otp", 5, Now + OtpLifetime).Error.Should().Be(LinkingFlowErrors.CodeExpired);

    [Fact]
    public void TheRightCode_WorksOnce()
    {
        var request = WithCode();

        request.VerifyCode("otp", 5, Now).IsSuccess.Should().BeTrue();
        request.VerifyCode("otp", 5, Now).IsFailure.Should().BeTrue();
    }

    [Fact]
    public void TheAuthorizationCode_IsRedeemedOnce_AndAReplayIsReported()
    {
        var request = WithCode();
        request.VerifyCode("otp", 5, Now);
        request.PhoneProven("501", "sealed-profile", Now);
        request.Approve("code-hash", Now).IsSuccess.Should().BeTrue();

        request.Redeem(IdentityLinkId.New(), Now.AddSeconds(5)).IsSuccess.Should().BeTrue();
        request.Redeem(IdentityLinkId.New(), Now.AddSeconds(6)).Error.Should().Be(LinkingFlowErrors.CodeReused);
        request.CodeHash.Should().Be("code-hash");
        request.SealedProfile.Should().BeNull();
    }

    [Fact]
    public void TheAuthorizationCode_ExpiresAfterAMinute()
    {
        var request = WithCode();
        request.VerifyCode("otp", 5, Now);
        request.PhoneProven("501", "sealed-profile", Now);
        request.Approve("code-hash", Now);

        request.Redeem(IdentityLinkId.New(), Now + AuthorizationRequest.CodeLifetime).IsFailure.Should().BeTrue();
    }

    [Fact]
    public void ASignIn_ClosesAfterItsLifetime() =>
        Start().CanSendCode("phone", Cooldown, Now + AuthorizationRequest.Lifetime).Error.Should().Be(LinkingFlowErrors.NotOpen);
}
