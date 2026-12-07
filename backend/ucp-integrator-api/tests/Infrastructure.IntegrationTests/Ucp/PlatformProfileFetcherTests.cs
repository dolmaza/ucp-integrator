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

    [Fact]
    public async Task Fetch_RemembersAFailure_SoARepeatedBadProfileCostsOneRequest()
    {
        Serve("/gone", Response.Create().WithStatusCode(404));
        Serve("/fine", Response.Create().WithBody(Profile));
        var fetcher = Fetcher(allowPrivate: true);

        (await fetcher.FetchAsync(Url("/gone"), default)).Error.Code.Should().Be(UcpErrorCodes.ProfileUnreachable);
        (await fetcher.FetchAsync(Url("/gone"), default)).Error.Code.Should().Be(UcpErrorCodes.ProfileUnreachable);

        _agent.LogEntries.Should().HaveCount(1);
        // The origin answered, so its other profiles are still fetched.
        (await fetcher.FetchAsync(Url("/fine"), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Fetch_DoesNotContactAnOriginThatKeepsBeingUnreachable_UntilTheMemoryLapses()
    {
        var fetcher = Fetcher(allowPrivate: true);
        var port = FreePort();
        // One failure could be a blip; the third within the minute (the default threshold) marks the origin down.
        for (var i = 0; i < 3; i++)
        {
            var failed = await fetcher.FetchAsync(new Uri($"http://127.0.0.1:{port}/profiles/a.json?try={i}"), default);
            failed.Error.Code.Should().Be(UcpErrorCodes.ProfileUnreachable);
        }

        // The origin comes up, but a caller varying the path within the minute does not get the gateway to try it again.
        using var late = WireMockServer.Start(port);
        late.Given(Request.Create().UsingGet()).RespondWith(Response.Create().WithBody(Profile));
        var second = await fetcher.FetchAsync(new Uri($"http://127.0.0.1:{port}/profiles/b.json?x=1"), default);

        second.Error.Code.Should().Be(UcpErrorCodes.ProfileUnreachable);
        late.LogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Fetch_RunsOnlyAFewFetchesAgainstOneOriginAtATime()
    {
        _agent.Given(Request.Create().WithPath("/slow").UsingGet())
            .RespondWith(Response.Create().WithDelay(TimeSpan.FromSeconds(1)).WithBody(Profile));
        var fetcher = Fetcher(allowPrivate: true);

        // Varying the query string defeats the cache, not the cap (the default is 4).
        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => fetcher.FetchAsync(Url($"/slow?i={i}"), default)));

        results.Count(r => r.IsSuccess).Should().Be(4);
        results.Where(r => r.IsFailure).Should().OnlyContain(r => r.Error.Code == UcpErrorCodes.ProfileUnreachable);
        _agent.LogEntries.Should().HaveCount(4);
    }

    [Fact]
    public async Task Fetch_ASingleUnreachableFetch_DoesNotShutTheOriginOut()
    {
        var fetcher = Fetcher(allowPrivate: true);
        var port = FreePort();
        (await fetcher.FetchAsync(new Uri($"http://127.0.0.1:{port}/profiles/a.json"), default)).IsFailure.Should().BeTrue();

        using var back = WireMockServer.Start(port);
        back.Given(Request.Create().UsingGet()).RespondWith(Response.Create().WithBody(Profile));

        (await fetcher.FetchAsync(new Uri($"http://127.0.0.1:{port}/profiles/a.json"), default)).IsSuccess.Should().BeTrue();
    }

    private static int FreePort()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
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
