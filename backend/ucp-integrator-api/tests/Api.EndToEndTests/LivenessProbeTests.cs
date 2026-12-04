using System.Net;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;

namespace UcpIntegrator.Api.EndToEndTests;

[Collection(ApiTestGroup.Name)]
public sealed class LivenessProbeTests(ApiFactory factory)
{
    [Theory]
    [InlineData("/alive")]
    [InlineData("/health")]
    public async Task Probe_IsAnonymousAndHealthy(string path)
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri(path, UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }
}
