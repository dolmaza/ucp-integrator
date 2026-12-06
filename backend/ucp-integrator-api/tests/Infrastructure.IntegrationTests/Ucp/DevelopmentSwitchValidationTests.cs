using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Infrastructure.Connectors;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;
using UcpIntegrator.Infrastructure.Ucp;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Ucp;

/// <summary>The switches that turn the SSRF guards off are for Development; any other environment refuses to start with one set.</summary>
public sealed class DevelopmentSwitchValidationTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void OutsideDevelopment_InsecureProfileUrls_AreRefused(string environment)
    {
        var read = () => Provider(environment, ("Ucp:AllowInsecureProfileUrls", "true")).GetRequiredService<IOptions<UcpOptions>>().Value;

        read.Should().Throw<OptionsValidationException>().WithMessage("*AllowInsecureProfileUrls*");
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void OutsideDevelopment_PrivateNetworks_AreRefused(string environment)
    {
        var read = () => Provider(environment, ("Connectors:Outbound:AllowPrivateNetworks", "true")).GetRequiredService<IOptions<OutboundOptions>>().Value;

        read.Should().Throw<OptionsValidationException>().WithMessage("*AllowPrivateNetworks*");
    }

    [Fact]
    public void Production_WithBothSwitchesOff_Starts()
    {
        var provider = Provider(Environments.Production);

        provider.GetRequiredService<IOptions<UcpOptions>>().Value.AllowInsecureProfileUrls.Should().BeFalse();
        provider.GetRequiredService<IOptions<OutboundOptions>>().Value.AllowPrivateNetworks.Should().BeFalse();
    }

    [Fact]
    public void Development_AllowsBothSwitches()
    {
        var provider = Provider(
            Environments.Development, ("Ucp:AllowInsecureProfileUrls", "true"), ("Connectors:Outbound:AllowPrivateNetworks", "true"));

        provider.GetRequiredService<IOptions<UcpOptions>>().Value.AllowInsecureProfileUrls.Should().BeTrue();
        provider.GetRequiredService<IOptions<OutboundOptions>>().Value.AllowPrivateNetworks.Should().BeTrue();
    }

    private static ServiceProvider Provider(string environment, params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings
                .Append(("Ucp:PublicBaseUrl", "https://agents.shop.test"))
                .ToDictionary(s => s.Item1, s => (string?)s.Item2))
            .Build();
        var services = new ServiceCollection().AddLogging().AddSingleton(TimeProvider.System)
            .AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = environment });
        services.AddUcp(configuration);
        services.AddConnectors(configuration);
        return services.BuildServiceProvider();
    }
}
