using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Application.UnitTests.Ucp;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Store;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.UnitTests.Checkout;

public sealed class CheckoutReadinessTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly CanonicalAddress Tbilisi = new("12 Rustaveli Ave", "Tbilisi", "GE");
    private static readonly FulfillmentOption Courier = new("courier", "Courier", FulfillmentKind.Shipping, new Money(500, "GEL"));

    [Fact]
    public void CompleteCheckout_IsReady()
    {
        var (status, messages) = Assess(Cart(new BuyerIdentity(Email: "n@example.ge"), Tbilisi, "courier"), C.Checkout, C.Fulfillment);

        status.Should().Be(CheckoutStatus.ReadyForComplete);
        messages.Should().BeEmpty();
    }

    [Fact]
    public void MissingContactAndAddress_AreRecoverable()
    {
        var (status, messages) = Assess(Cart(buyer: null, address: null, option: null), C.Checkout, C.Fulfillment);

        status.Should().Be(CheckoutStatus.Incomplete);
        messages.Select(m => (m.Code, m.Path)).Should().Equal(
            ("missing", "$.buyer.email"), ("missing", "$.fulfillment.methods[0].destinations"));
    }

    [Fact]
    public void RequiredPersonalId_WithoutTheBuyerIdentityExtension_Escalates()
    {
        var fields = BuyerFieldRequirements.Default with { PersonalId = true };

        var (status, messages) = Assess(Cart(new BuyerIdentity(Email: "n@example.ge"), Tbilisi, "courier"), fields, C.Checkout, C.Fulfillment);

        status.Should().Be(CheckoutStatus.RequiresEscalation);
        messages.Should().ContainSingle(m => m.Severity == "requires_buyer_input");
    }

    [Fact]
    public void RequiredPersonalId_WithTheExtension_IsAskedOfTheAgent()
    {
        var fields = BuyerFieldRequirements.Default with { PersonalId = true };

        var (status, messages) = Assess(
            Cart(new BuyerIdentity(Email: "n@example.ge"), Tbilisi, "courier"), fields, C.Checkout, C.Fulfillment, C.BuyerIdentity);

        status.Should().Be(CheckoutStatus.Incomplete);
        messages.Should().ContainSingle(m => m.Path == "$.buyer.personal_id");
    }

    [Fact]
    public void AddressNobodyDeliversTo_IsUndeliverable()
    {
        var (_, messages) = Assess(Cart(new BuyerIdentity(Email: "n@example.ge"), Tbilisi, null), BuyerFieldRequirements.Default, [], C.Checkout, C.Fulfillment);

        messages.Should().ContainSingle(m => m.Code == "address_undeliverable");
    }

    private static (CheckoutStatus, IReadOnlyList<Application.Ucp.Models.Common.UcpMessage>) Assess(CanonicalCart cart, params string[] capabilities) =>
        Assess(cart, BuyerFieldRequirements.Default, capabilities);

    private static (CheckoutStatus, IReadOnlyList<Application.Ucp.Models.Common.UcpMessage>) Assess(
        CanonicalCart cart, BuyerFieldRequirements fields, params string[] capabilities) =>
        Assess(cart, fields, [Courier], capabilities);

    private static (CheckoutStatus, IReadOnlyList<Application.Ucp.Models.Common.UcpMessage>) Assess(
        CanonicalCart cart, BuyerFieldRequirements fields, IReadOnlyList<FulfillmentOption> options, params string[] capabilities)
    {
        var session = CheckoutSession.Start(cart.Ref, "GEL", UcpTestSessions.Agent, null, Now, TimeSpan.FromHours(6));
        return CheckoutReadiness.Assess(UcpTestSessions.With(capabilities), new CheckoutState(session, cart, options), fields);
    }

    private static CanonicalCart Cart(BuyerIdentity? buyer, CanonicalAddress? address, string? option) => new(
        "cart-1", "GEL", [new CartLine("101", "Saperavi", 1, new Money(3450, "GEL"), new Money(3450, "GEL"))],
        new Money(3450, "GEL"), new Money(3450, "GEL"), Buyer: buyer, ShippingAddress: address, SelectedFulfillmentOptionId: option);
}
