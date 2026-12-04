using System.Text.Json.Nodes;
using System.Web;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace UcpIntegrator.Api.EndToEndTests.Infrastructure;

/// <summary>
/// Answers every request of a full mock-shop test run exactly as the real mock shop did when it was recorded
/// (Infrastructure.IntegrationTests/Connectors/Fixtures/mock-shop-exchanges.json), keyed on the API key it expects.
/// </summary>
public sealed class RecordedShop : IDisposable
{
    public const string ApiKey = "mock-shop-dev-key";

    private readonly WireMockServer _server = WireMockServer.Start();

    public RecordedShop()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "mock-shop-exchanges.json");
        foreach (var exchange in JsonNode.Parse(File.ReadAllText(file))!["exchanges"]!.AsArray())
        {
            var request = Request.Create()
                .WithPath((string)exchange!["request"]!["path"]!)
                .UsingMethod((string)exchange["request"]!["method"]!)
                .WithHeader("X-Api-Key", ApiKey);
            var query = HttpUtility.ParseQueryString((string)exchange["request"]!["query"]!);
            foreach (var name in query.AllKeys)
            {
                request = request.WithParam(name!, query[name]!);
            }

            _server.Given(request).RespondWith(Response.Create()
                .WithStatusCode((int)exchange["response"]!["status"]!)
                .WithHeader("Content-Type", "application/json")
                .WithBody(exchange["response"]!["body"]!.ToJsonString()));
        }

        _server.Given(Request.Create().WithPath("/*")).AtPriority(100)
            .RespondWith(Response.Create().WithStatusCode(401).WithBodyAsJson(new { code = "unauthorized", message = "Missing or wrong API key." }));
    }

    public string Url => _server.Url!;

    public void Dispose()
    {
        _server.Stop();
        _server.Dispose();
    }
}
