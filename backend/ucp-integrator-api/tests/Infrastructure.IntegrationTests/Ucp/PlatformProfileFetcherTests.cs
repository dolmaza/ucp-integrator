using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Infrastructure.Ucp;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Ucp;

public sealed class PlatformProfileFetcherTests : IDisposable
{
    private const string Profile = """{ "ucp": { "version": "2026-08-25", "capabilities": {} } }""";

    private readonly WireMockServer _agent = WireMockServer.Start();

    public void Dispose()
    {
        _agent.Stop();
        _agent.Dispose();
    }

    [Fact]
    public async Task Fetch_ReadsAndCachesPerMaxAge()
    {
        Serve("/cached", Response.Create().WithHeader("Cache-Control", "max-age=60").WithBody(Profile));
        var fetcher = Fetcher(allowPrivate: true);

        (await fetcher.FetchAsync(Url("/cached"), default)).IsSuccess.Should().BeTrue();
        (await fetcher.FetchAsync(Url("/cached"), default)).IsSuccess.Should().BeTrue();

        _agent.LogEntries.Should().HaveCount(1);
    }

    [Fact]
    public async Task Fetch_NeverFollowsRedirects()
    {
        Serve("/moved", Response.Create().WithStatusCode(302).WithHeader("Location", "http://169.254.169.254/latest"));

        var result = await Fetcher(allowPrivate: true).FetchAsync(Url("/moved"), default);

        result.Error.Code.Should().Be(UcpErrorCodes.ProfileUnreachable);
    }

    [Fact]
    public async Task Fetch_RefusesPrivateAddressesUnlessAllowed()
    {
        Serve("/private", Response.Create().WithBody(Profile));

        var result = await Fetcher(allowPrivate: false).FetchAsync(Url("/private"), default);

        result.Error.Code.Should().Be(UcpErrorCodes.ProfileUnreachable);
        _agent.LogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Fetch_RejectsInvalidJsonAndOversizedDocuments()
    {
        Serve("/broken", Response.Create().WithBody("{ not json"));
        Serve("/huge", Response.Create().WithBody(new string(' ', 300 * 1024) + Profile));
        var fetcher = Fetcher(allowPrivate: true);

        (await fetcher.FetchAsync(Url("/broken"), default)).Error.Code.Should().Be(UcpErrorCodes.ProfileMalformed);
        (await fetcher.FetchAsync(Url("/huge"), default)).Error.Code.Should().Be(UcpErrorCodes.ProfileMalformed);
    }

    private void Serve(string path, IResponseBuilder response) => _agent.Given(Request.Create().WithPath(path).UsingGet()).RespondWith(response);

    private Uri Url(string path) => new($"{_agent.Url}{path}");

    private static IPlatformProfileFetcher Fetcher(bool allowPrivate)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ucp:AllowInsecureProfileUrls"] = allowPrivate.ToString(),
                ["Ucp:PublicBaseUrl"] = "https://agents.shop.test",
            })
            .Build();
        var services = new ServiceCollection().AddLogging().AddSingleton(TimeProvider.System)
            // The switch for private addresses is refused outside Development.
            .AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = allowPrivate ? Environments.Development : Environments.Production });
        services.AddUcp(configuration);
        return services.BuildServiceProvider().GetRequiredService<IPlatformProfileFetcher>();
    }
}
