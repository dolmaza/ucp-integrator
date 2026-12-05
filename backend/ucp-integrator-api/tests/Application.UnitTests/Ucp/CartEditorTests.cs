using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.UnitTests.Ucp;

public sealed class CartEditorTests
{
    private static readonly CanonicalCart Empty = new("cart-1", "GEL", [], new Money(0, "GEL"), new Money(0, "GEL"));
    private static readonly Error Refused = Error.Validation(PlatformErrorCodes.For(CanonicalErrorCode.DiscountInvalid), "no");

    [Fact]
    public async Task RefusedCodes_AreRetriedOneByOneSoTheValidOnesStillApply()
    {
        var port = new Mock<ICartPort>();
        port.Setup(p => p.ApplyDiscountCodesAsync(It.IsAny<ApplyDiscountCodesInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ApplyDiscountCodesInput input, CancellationToken _) => input.Codes.Contains("NOPE")
                ? Result.Failure<CanonicalCart>(Refused)
                : Empty with { Discounts = [.. input.Codes.Select(c => new AppliedDiscount(c, new Money(100, "GEL")))] });
        List<UcpMessage> messages = [];

        var result = await new CartEditor(NullLogger<CartEditor>.Instance)
            .SetDiscountCodesAsync(port.Object, Empty, ["WELCOME10", "NOPE"], messages, CancellationToken.None);

        result.Value.Discounts!.Select(d => d.Code).Should().Equal("WELCOME10");
        messages.Should().ContainSingle(m => m.Code == "discount_code_invalid" && m.Path == "$.discounts.codes[1]");
    }

    [Fact]
    public async Task PlatformOutage_IsAServiceFailureNotAMessage()
    {
        var port = new Mock<ICartPort>();
        port.Setup(p => p.ApplyDiscountCodesAsync(It.IsAny<ApplyDiscountCodesInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<CanonicalCart>(Error.Failure(PlatformErrorCodes.For(CanonicalErrorCode.Unavailable), "down")));
        List<UcpMessage> messages = [];

        var result = await new CartEditor(NullLogger<CartEditor>.Instance)
            .SetDiscountCodesAsync(port.Object, Empty, ["WELCOME10"], messages, CancellationToken.None);

        result.Error.Code.Should().Be("service_unavailable");
        messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("101", "101", null)]
    [InlineData("101::75cl", "101", "75cl")]
    public void ItemReference_RoundTrips(string id, string product, string? variant)
    {
        Application.Ucp.Mapping.ItemReference.TryParse(id, out var reference).Should().BeTrue();

        reference.Should().Be(new Application.Ucp.Mapping.ItemReference(product, variant));
        reference.ToString().Should().Be(id);
    }
}
