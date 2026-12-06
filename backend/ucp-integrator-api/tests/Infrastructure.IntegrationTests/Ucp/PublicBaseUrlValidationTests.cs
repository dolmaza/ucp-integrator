using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Infrastructure.Ucp;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Ucp;

/// <summary>Outside Development the gateway's public origin is configured, never taken from the Host header.</summary>
public sealed class PublicBaseUrlValidationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://agents.shop.ge")]
    [InlineData("https://agents.shop.ge/ucp")]
    [InlineData("agents.shop.ge")]
    public void Production_RefusesAMissingOrNonHttpsOrigin(string? url)
    {
        var options = Options(Environments.Production, url);

        var read = () => options.Value;

        read.Should().Throw<OptionsValidationException>().WithMessage("*PublicBaseUrl*");
    }

    [Theory]
    [InlineData("https://agents.shop.ge")]
    [InlineData("https://agents.shop.ge/")]
    public void Production_AcceptsAnHttpsOrigin(string url) =>
        Options(Environments.Production, url).Value.PublicBaseUrl.Should().Be(url);

    [Fact]
    public void Development_FallsBackToTheRequestOrigin() =>
        Options(Environments.Development, null).Value.PublicBaseUrl.Should().BeNull();

    private static IOptions<UcpOptions> Options(string environment, string? publicBaseUrl)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ucp:PublicBaseUrl"] = publicBaseUrl })
            .Build();
        var services = new ServiceCollection().AddLogging().AddSingleton(TimeProvider.System)
            .AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = environment });
        services.AddUcp(configuration);
        return services.BuildServiceProvider().GetRequiredService<IOptions<UcpOptions>>();
    }
}
