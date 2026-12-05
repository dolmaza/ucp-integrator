using Moq;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Application.Ucp.Profile;
using UcpIntegrator.Application.UnitTests.Connectors;
using UcpIntegrator.Domain.Connectors.Manifest;

namespace UcpIntegrator.Application.UnitTests.Ucp;

internal static class UcpTestSessions
{
    public const string Agent = "https://agent.example/profile";

    public static UcpSession With(params string[] capabilities) => With(new Mock<ICartPort>().Object, capabilities);

    public static UcpSession With(ICartPort cart, params string[] capabilities)
    {
        var manifest = ConnectorManifest.From(ConnectorFixtures.MockShop);
        var all = BusinessCapabilities.For(manifest);
        var ports = new CommercePorts(1, manifest, Mock.Of<ICatalogPort>(), cart, Mock.Of<IOrderPort>(), Mock.Of<IPaymentPort>(), null, null, null);
        return new UcpSession(Application.Ucp.UcpProtocol.Version, Agent, all.Where(c => capabilities.Contains(c.Key)).ToDictionary(), ports);
    }
}
