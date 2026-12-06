using System.Net;
using Microsoft.AspNetCore.Hosting;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;

namespace UcpIntegrator.Api.EndToEndTests;

[Collection(ApiTestGroup.Name)]
public sealed class OpenApiExposureTests(ApiFactory factory)
{
    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task OpenApiDocument_IsServedOnlyInDevelopment(string environment, HttpStatusCode expected)
    {
        await using var host = factory.WithWebHostBuilder(b => b
            .UseEnvironment(environment)
            // Required outside Development.
            .UseSetting("Ucp:PublicBaseUrl", "https://agents.shop.test")
            // The fixture's development switch is refused outside Development.
            .UseSetting("Connectors:Outbound:AllowPrivateNetworks", environment == "Development" ? "true" : "false"));
        using var client = host.CreateClient();

        var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task OpenApiDocument_DeclaresBearerScheme()
    {
        using var client = factory.CreateClient();

        var document = await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        document.Should().Contain("\"bearer\"").And.Contain("/admin/auth/login");
    }
}
