using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Domain.UnitTests.Checkout;

public sealed class CheckoutCompletionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private static CheckoutSession Ready()
    {
        var session = CheckoutSession.Start("cart_1", "GEL", "https://agent.example/profile", null, Now, TimeSpan.FromHours(6));
        session.Assess(CheckoutStatus.ReadyForComplete, Now);
        return session;
    }

    private static CheckoutSession Placed()
    {
        var session = Ready();
        session.BeginCompletion(Now).IsSuccess.Should().BeTrue();
        session.RecordOrder("101", "GE-101", "https://shop.test/orders/101", Now).IsSuccess.Should().BeTrue();
        return session;
    }

    [Fact]
    public void BeginCompletion_NeedsAReadySession()
    {
        var session = CheckoutSession.Start("cart_1", "GEL", "https://agent.example/profile", null, Now, TimeSpan.FromHours(6));

        session.BeginCompletion(Now).Error.Should().Be(CheckoutErrors.NotReadyForCompletion);
    }

    [Fact]
    public void BeginCompletion_HoldsTheSessionUntilTheLeaseRunsOut()
    {
        var session = Ready();
        session.BeginCompletion(Now);

        session.BeginCompletion(Now.AddSeconds(30)).Error.Should().Be(CheckoutErrors.CompleteInProgress);
        session.EnsureUpdatable().Error.Should().Be(CheckoutErrors.CompleteInProgress);
        session.BeginCompletion(Now + CheckoutSession.CompletionLease).IsSuccess.Should().BeTrue("a completion that died must not lock the session for ever");
    }

    [Fact]
    public void Complete_RecordsThePaymentAndTheOrder()
    {
        var session = Placed();

        session.Complete(PaymentPath.CashOnDelivery, "cash_on_delivery", 3450, null, Now).IsSuccess.Should().BeTrue();

        session.Status.Should().Be(CheckoutStatus.Completed);
        session.PlatformOrderRef.Should().Be("101");
        session.OrderLabel.Should().Be("GE-101");
        session.ChargedAmountMinor.Should().Be(3450);
        session.CompletedAt.Should().Be(Now);
        session.Cancel(Now).Error.Should().Be(CheckoutErrors.AlreadyCompleted);
    }

    [Fact]
    public void Complete_AnnouncesTheOrderToFollow()
    {
        var session = Placed();
        session.DequeueDomainEvents();

        session.Complete(PaymentPath.CashOnDelivery, "cash_on_delivery", 3450, null, Now);

        session.DequeueDomainEvents().OfType<CheckoutCompleted>().Should().ContainSingle().Which.Should().Be(new CheckoutCompleted(
            session.Id, "101", "https://agent.example/profile", "GEL", 3450, "GE-101", "https://shop.test/orders/101", Now));
    }

    [Fact]
    public void AwaitPayment_EscalatesUntilThePlatformConfirmsIt()
    {
        var session = Placed();

        session.AwaitPayment(PaymentPath.HostedPage, "hosted_page", "https://shop.test/pay/101", Now);

        session.Status.Should().Be(CheckoutStatus.RequiresEscalation);
        session.IsAwaitingPayment.Should().BeTrue();
        session.PaymentUrl.Should().Be("https://shop.test/pay/101");
        session.EnsureUpdatable().Error.Should().Be(CheckoutErrors.OrderPlaced, "the cart is now an order");

        session.ConfirmPayment(3450, Now).IsSuccess.Should().BeTrue();
        session.Status.Should().Be(CheckoutStatus.Completed);
        session.PaymentPath.Should().Be(PaymentPath.HostedPage);
        session.PaymentUrl.Should().BeNull();
    }

    [Fact]
    public void PaymentFailed_KeepsTheOrderForAnotherAttempt()
    {
        var session = Placed();

        session.PaymentFailed(Now);

        session.Status.Should().Be(CheckoutStatus.ReadyForComplete);
        session.HasOrder.Should().BeTrue();
        session.IsAssessable.Should().BeFalse("the cart is gone; the order's snapshot stands");
        session.BeginCompletion(Now).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void AnOrderWhosePaymentFailed_IsCompletedWhenThePlatformReportsItSettled()
    {
        var session = Placed();
        session.PaymentFailed(Now);
        session.HasUnsettledOrder.Should().BeTrue();

        session.ConfirmPayment(3450, Now).IsSuccess.Should().BeTrue();

        session.Status.Should().Be(CheckoutStatus.Completed);
        session.HasUnsettledOrder.Should().BeFalse();
    }

    [Fact]
    public void BeforeAnOrder_NoPaymentCanBeConfirmed()
    {
        var session = Ready();

        session.ConfirmPayment(3450, Now).Error.Should().Be(CheckoutErrors.NotCompleting);
        session.HasUnsettledOrder.Should().BeFalse();
    }

    [Fact]
    public void AbandonCompletion_BeforeAnOrder_ReturnsTheSessionToReady()
    {
        var session = Ready();
        session.BeginCompletion(Now);

        session.AbandonCompletion(Now).IsSuccess.Should().BeTrue();

        session.Status.Should().Be(CheckoutStatus.ReadyForComplete);
        session.EnsureUpdatable().IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ASessionWithAnOrder_DoesNotExpireByTheClock()
    {
        var session = Placed();
        session.AwaitPayment(PaymentPath.HostedPage, "hosted_page", "https://shop.test/pay/101", Now);

        session.ExpireIfDue(Now.AddDays(1)).Should().BeFalse();
        session.Status.Should().Be(CheckoutStatus.RequiresEscalation);
    }

    [Fact]
    public void WhileTheBuyerMayStillBePayingOnThePlatformsPage_NoSecondPaymentBegins()
    {
        var session = Placed();
        session.AwaitPayment(PaymentPath.HostedPage, "hosted_page", "https://shop.test/pay/101", Now);

        session.BeginCompletion(Now.AddMinutes(10)).Error.Should().Be(CheckoutErrors.PaymentPending);
        session.Status.Should().Be(CheckoutStatus.RequiresEscalation);
    }

    [Fact]
    public void AReservedCharge_StaysWithAPaymentAwaitingConfirmation_AndCountsOnceConfirmed()
    {
        var session = Placed();
        session.ReserveCharge(PaymentPath.SavedToken, "link_1", "501", 3450, Now).IsSuccess.Should().BeTrue();

        session.AwaitPayment(PaymentPath.SavedToken, "saved_card", "https://shop.test/3ds/101", Now);
        session.LinkedIdentityId.Should().Be("link_1");
        session.ChargedAmountMinor.Should().Be(3450);

        session.ConfirmPayment(3450, Now);
        session.Status.Should().Be(CheckoutStatus.Completed);
        session.LinkedIdentityId.Should().Be("link_1");
        session.ChargedCustomerRef.Should().Be("501", "the confirmed charge counts toward the customer's daily limit");
    }

    [Fact]
    public void AReservedCharge_IsReleasedWhenTheCompletionEndsWithoutPaying()
    {
        var abandoned = Ready();
        abandoned.BeginCompletion(Now);
        abandoned.ReserveCharge(PaymentPath.SavedToken, "link_1", "501", 3450, Now);
        abandoned.AbandonCompletion(Now);

        var declined = Placed();
        declined.ReserveCharge(PaymentPath.SavedToken, "link_1", "501", 3450, Now);
        declined.PaymentFailed(Now);

        foreach (var session in new[] { abandoned, declined })
        {
            session.Status.Should().Be(CheckoutStatus.ReadyForComplete);
            session.LinkedIdentityId.Should().BeNull();
            session.ChargedCustomerRef.Should().BeNull();
            session.ChargedAmountMinor.Should().BeNull();
        }
    }

    [Fact]
    public void ReserveCharge_NeedsACompletionInProgress() =>
        Ready().ReserveCharge(PaymentPath.SavedToken, "link_1", "501", 3450, Now).Error.Should().Be(CheckoutErrors.NotCompleting);
}
