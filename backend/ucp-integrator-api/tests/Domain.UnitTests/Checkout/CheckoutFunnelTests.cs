using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Domain.UnitTests.Checkout;

/// <summary>The funnel milestones a session records (ADR-0018): set the first time, never moved.</summary>
public sealed class CheckoutFunnelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private static CheckoutSession Start() =>
        CheckoutSession.Start("cart_1", "GEL", "https://agent.example/profile", null, Now, TimeSpan.FromHours(6));

    [Fact]
    public void ReadyAt_IsSetTheFirstTimeTheSessionIsReady_AndKept()
    {
        var session = Start();
        session.Assess(CheckoutStatus.Incomplete, Now);
        session.ReadyAt.Should().BeNull();

        session.Assess(CheckoutStatus.ReadyForComplete, Now.AddMinutes(1));
        session.Assess(CheckoutStatus.Incomplete, Now.AddMinutes(2));
        session.Assess(CheckoutStatus.ReadyForComplete, Now.AddMinutes(3));

        session.ReadyAt.Should().Be(Now.AddMinutes(1));
    }

    [Fact]
    public void EscalatedAt_IsSetWhenTheBuyerIsSentToPay_AndKeptAfterCompletion()
    {
        var session = Start();
        session.Assess(CheckoutStatus.ReadyForComplete, Now);
        session.BeginCompletion(Now).IsSuccess.Should().BeTrue();
        session.RecordOrder("101", "GE-101", null, Now).IsSuccess.Should().BeTrue();
        session.EscalatedAt.Should().BeNull();

        session.AwaitPayment(PaymentPath.HostedPage, "hosted", "https://shop.test/pay/101", Now.AddMinutes(1)).IsSuccess.Should().BeTrue();
        session.ConfirmPayment(6900, Now.AddMinutes(5)).IsSuccess.Should().BeTrue();

        session.EscalatedAt.Should().Be(Now.AddMinutes(1));
        session.CompletedAt.Should().Be(Now.AddMinutes(5));
    }
}
