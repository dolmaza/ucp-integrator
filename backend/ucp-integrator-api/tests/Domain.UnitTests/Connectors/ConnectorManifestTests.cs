using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Manifest;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Domain.UnitTests.Connectors;

public sealed class ConnectorManifestTests
{
    [Fact]
    public void RequiredOperationsAndAPath_AreComplete()
    {
        var manifest = TestDefinitions.Complete().DeriveManifest();

        manifest.IsComplete.Should().BeTrue();
        manifest.MissingRequiredOperations.Should().BeEmpty();
        manifest.PaymentPaths.Should().Equal(PaymentPath.CashOnDelivery);
    }

    [Fact]
    public void MissingRequiredOperation_IsReported()
    {
        var keys = OperationCatalog.All.Where(o => o.Required && o.Key != OperationKeys.CartGet).Select(o => o.Key);

        var manifest = TestDefinitions.With(keys, PaymentPath.HostedPage).DeriveManifest();

        manifest.IsComplete.Should().BeFalse();
        manifest.MissingRequiredOperations.Should().Equal(OperationKeys.CartGet);
        manifest.Ports.Single(p => p.Port == CommercePort.Cart).Level.Should().Be(PortSupportLevel.Partial);
    }

    [Fact]
    public void NoPaymentPath_IsIncomplete() =>
        TestDefinitions.Required().DeriveManifest().IsComplete.Should().BeFalse();

    [Fact]
    public void SavedTokenPath_WithoutItsOperations_IsNotAdvertised()
    {
        var manifest = TestDefinitions.Required(PaymentPath.HostedPage, PaymentPath.SavedToken).DeriveManifest();

        manifest.PaymentPaths.Should().Equal(PaymentPath.HostedPage);
        manifest.UnsupportedPaymentPaths.Should().Equal(PaymentPath.SavedToken);
        manifest.IsComplete.Should().BeFalse();
    }

    [Fact]
    public void SavedTokenPath_WithItsOperations_IsAdvertised()
    {
        var keys = OperationCatalog.All.Where(o => o.Required).Select(o => o.Key)
            .Concat(ConnectorManifest.OperationsRequiredFor(PaymentPath.SavedToken));

        var manifest = TestDefinitions.With(keys, PaymentPath.SavedToken).DeriveManifest();

        manifest.PaymentPaths.Should().Equal(PaymentPath.SavedToken);
        manifest.IsComplete.Should().BeTrue();
        manifest.Supports(OperationKeys.PaymentPayWithSavedToken).Should().BeTrue();
    }

    [Fact]
    public void OptionalPortWithNoOperations_IsNone() =>
        TestDefinitions.Complete().DeriveManifest().Ports.Single(p => p.Port == CommercePort.Fulfillment)
            .Should().Match<PortSupport>(p => p.Level == PortSupportLevel.None && !p.Required);
}
