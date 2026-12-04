using UcpIntegrator.Infrastructure.Connectors.Declarative.Requests;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.Engine;

public sealed class RequestBuilderTests
{
    [Theory]
    [InlineData("https://other.example/v2/products", true)]
    [InlineData("http://shop:8080/api", true)]
    [InlineData("/products", false)] // an absolute file:// URI on Linux, a relative path everywhere for a connector
    [InlineData("products/batch?ids=1", false)]
    [InlineData("file:///etc/passwd", false)]
    public void OnlyAWebUrl_ReplacesTheBaseUrl(string path, bool replaces) =>
        RequestBuilder.IsWebUrl(path).Should().Be(replaces);
}
