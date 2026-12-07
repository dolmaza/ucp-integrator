using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ap2;

namespace UcpIntegrator.Application.UnitTests.Ap2;

/// <summary>Security review M1: what a mandate must say before it charges a saved card with no buyer present.</summary>
public sealed class SavedCardMandateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private static long In(TimeSpan time) => (Now + time).ToUnixTimeSeconds();

    private static JsonObject Closed(long? exp) => Timed(new JsonObject { ["vct"] = CheckoutMandateVerifier.ClosedType }, exp);

    private static JsonObject Open(long? exp, params string[] constraintTypes) => Timed(
        new JsonObject
        {
            ["vct"] = CheckoutMandateVerifier.OpenType,
            ["constraints"] = new JsonArray([.. constraintTypes.Select(t => (JsonNode)new JsonObject { ["type"] = t })]),
        },
        exp);

    private static JsonObject Timed(JsonObject claims, long? exp)
    {
        if (exp is not null)
        {
            claims["exp"] = exp;
        }

        return claims;
    }

    private static Ap2Failure? Check(JsonObject closed, params JsonObject[] open) =>
        SavedCardMandate.Check(new VerifiedCheckoutMandate(closed, open, "jwt"), Now);

    private static JsonObject GoodOpen() => Open(In(TimeSpan.FromDays(7)), MandateConstraints.AllowedMerchants, MandateConstraints.LineItems);

    [Fact]
    public void AnOpenMandateWithMerchantsItemsAndExpiries_MayCharge() =>
        Check(Closed(In(TimeSpan.FromMinutes(10))), GoodOpen()).Should().BeNull();

    [Fact]
    public void ABuyerPresentMandate_MayNot() =>
        Check(Closed(In(TimeSpan.FromMinutes(10))))!.Message.Should().Contain("approved in advance");

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AnOpenMandateThatLeavesMerchantsOrItemsOpen_MayNot(bool merchants, bool items)
    {
        List<string> types = [];
        if (merchants)
        {
            types.Add(MandateConstraints.AllowedMerchants);
        }

        if (items)
        {
            types.Add(MandateConstraints.LineItems);
        }

        Check(Closed(In(TimeSpan.FromMinutes(10))), Open(In(TimeSpan.FromDays(7)), [.. types]))!.Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);
    }

    [Fact]
    public void MandatesThatNeverExpire_MayNot()
    {
        Check(Closed(null), GoodOpen())!.Message.Should().Contain("closed mandate carries no `exp`");
        Check(Closed(In(TimeSpan.FromMinutes(10))), Open(null, MandateConstraints.AllowedMerchants, MandateConstraints.LineItems))!
            .Message.Should().Contain("open mandate carries no `exp`");
    }

    [Fact]
    public void MandatesThatReachTooFarAhead_MayNot()
    {
        Check(Closed(In(TimeSpan.FromDays(2))), GoodOpen())!.Message.Should().Contain("24 hours");
        Check(Closed(In(TimeSpan.FromMinutes(10))), Open(In(TimeSpan.FromDays(60)), MandateConstraints.AllowedMerchants, MandateConstraints.LineItems))!
            .Message.Should().Contain("31 days");
        Check(Closed(In(TimeSpan.FromHours(23))), Open(In(TimeSpan.FromDays(30)), MandateConstraints.AllowedMerchants, MandateConstraints.LineItems))
            .Should().BeNull();
    }
}
