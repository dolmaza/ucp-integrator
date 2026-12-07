using System.Net;
using System.Runtime.CompilerServices;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace UcpIntegrator.Infrastructure.IntegrationTests;

internal static class TestProcess
{
    /// <summary>
    /// The first test of each class used to fail at random with a transport timeout. Its first request to a stand-in
    /// HTTP server pays for everything that is cold (the server's pipeline, the HTTP client, resolving
    /// <c>localhost</c>): one to two seconds alone, more than the ten-second timeout under test when every class
    /// starts at once and containers are starting too. Here that cost is paid once, before any test runs, and the
    /// thread pool is given room for classes that block a thread while they start.
    /// </summary>
    [ModuleInitializer]
    internal static void WarmUp()
    {
        ThreadPool.SetMinThreads(64, 64);
        using var server = WireMockServer.Start();
        server.Given(Request.Create().UsingAnyMethod()).RespondWith(Response.Create().WithBody("ok"));

        // Nothing here may use a type of this assembly on another thread: it waits for this initializer to end.
        Dns.GetHostAddresses("localhost");
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        using var first = client.GetAsync(new Uri(server.Url!)).GetAwaiter().GetResult();
    }
}
