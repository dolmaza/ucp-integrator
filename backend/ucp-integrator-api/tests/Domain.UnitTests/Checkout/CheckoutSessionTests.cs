using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Domain.UnitTests.Checkout;

public sealed class CheckoutSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Start_OpensAnIncompleteShippingSessionThatExpires()
    {
        var session = Start();

        session.Id.Value.Should().StartWith("chk_");
        session.Status.Should().Be(CheckoutStatus.Incomplete);
        session.FulfillmentMethod.Should().Be(FulfillmentMethodType.Shipping);
        session.ExpiresAt.Should().Be(Now.AddHours(6));
        session.BelongsTo("https://agent.example/profile").Should().BeTrue();
        session.BelongsTo("https://other.example/profile").Should().BeFalse();
    }

    [Fact]
    public void Cancel_IsIdempotent()
    {
        var session = Start();

        session.Cancel(Now).IsSuccess.Should().BeTrue();
        var revision = session.Revision;
        session.Cancel(Now.AddMinutes(1)).IsSuccess.Should().BeTrue();

        session.Status.Should().Be(CheckoutStatus.Canceled);
        session.Revision.Should().Be(revision, "a repeated cancel changes nothing");
        session.EnsureUpdatable().Error.Should().Be(CheckoutErrors.AlreadyCanceled);
    }

    [Fact]
    public void ExpireIfDue_CancelsOnlyAfterTheExpiry()
    {
        var session = Start();

        session.ExpireIfDue(Now.AddHours(5)).Should().BeFalse();
        session.ExpireIfDue(Now.AddHours(6)).Should().BeTrue();

        session.Status.Should().Be(CheckoutStatus.Canceled);
        session.CanceledAt.Should().Be(session.ExpiresAt);
    }

    [Fact]
    public void Assess_RecordsTheStatusAndBumpsTheRevisionOnlyOnChange()
    {
        var session = Start();
        var revision = session.Revision;

        session.Assess(CheckoutStatus.Incomplete, Now).IsSuccess.Should().BeTrue();
        session.Revision.Should().Be(revision);

        session.Assess(CheckoutStatus.ReadyForComplete, Now).IsSuccess.Should().BeTrue();
        session.Status.Should().Be(CheckoutStatus.ReadyForComplete);
        session.Revision.Should().Be(revision + 1);
    }

    [Fact]
    public void Assess_RefusesTerminalStatuses() =>
        FluentActions.Invoking(() => Start().Assess(CheckoutStatus.Completed, Now)).Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void ChooseFulfillmentMethod_IsRefusedOnceCanceled()
    {
        var session = Start();
        session.ChooseFulfillmentMethod(FulfillmentMethodType.Pickup, Now).IsSuccess.Should().BeTrue();
        session.Cancel(Now);

        session.ChooseFulfillmentMethod(FulfillmentMethodType.Shipping, Now).Error.Should().Be(CheckoutErrors.AlreadyCanceled);
        session.FulfillmentMethod.Should().Be(FulfillmentMethodType.Pickup);
    }

    [Fact]
    public void ShippingDestination_KeepsTheAgentsIdAndFallsBackToTheDefault()
    {
        var session = Start();

        session.NameShippingDestination("dest_2", Now).IsSuccess.Should().BeTrue();
        session.ShippingDestinationId.Should().Be("dest_2");

        session.NameShippingDestination(null, Now);
        session.ShippingDestinationId.Should().Be(CheckoutSession.DefaultShippingDestinationId);

        session.NameShippingDestination(new string('x', 65), Now).Error.Should().Be(CheckoutErrors.DestinationIdTooLong);
    }

    [Fact]
    public void OpenCartId_HoldsTheCartOnlyWhileTheSessionIsOpen()
    {
        var cartId = UcpIntegrator.Domain.Carts.CartSessionId.New();
        var session = CheckoutSession.Start("cart-ref", "GEL", "https://agent.example/p", cartId, Now, TimeSpan.FromHours(6));

        session.OpenCartId.Should().Be(cartId);
        session.Cancel(Now);
        session.OpenCartId.Should().BeNull();
    }

    private static CheckoutSession Start() =>
        CheckoutSession.Start("cart-1", "GEL", "https://agent.example/profile", null, Now, TimeSpan.FromHours(6));
}
