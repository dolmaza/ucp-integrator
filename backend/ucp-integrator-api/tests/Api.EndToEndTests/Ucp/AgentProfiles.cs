using System.Text.Json.Nodes;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>Agent platform profiles, as the conformance suite's mock agent serves them.</summary>
public sealed class AgentProfiles : IDisposable
{
    public const string Full = "full";
    public const string CatalogOnly = "catalog-only";
    public const string NoExtensions = "no-extensions";
    public const string OldVersion = "old-version";
    public const string Missing = "missing";

    private const string Version = "2026-08-25";

    private readonly WireMockServer _server = WireMockServer.Start();

    public AgentProfiles()
    {
        Serve(Full, Version,
            "dev.ucp.shopping.checkout", "dev.ucp.shopping.cart", "dev.ucp.shopping.catalog.search", "dev.ucp.shopping.catalog.lookup",
            "dev.ucp.shopping.fulfillment", "dev.ucp.shopping.discount",
            "com.ucpintegration.shopping.buyer_identity", "com.ucpintegration.shopping.address_details");
        Serve(CatalogOnly, Version, "dev.ucp.shopping.catalog.search", "dev.ucp.shopping.catalog.lookup");
        Serve(NoExtensions, Version, "dev.ucp.shopping.checkout", "dev.ucp.shopping.cart");
        Serve(OldVersion, "2025-01-01", "dev.ucp.shopping.checkout");
    }

    public string UrlOf(string profile) => $"{_server.Url}/profiles/{profile}.json";

    public void Dispose()
    {
        _server.Stop();
        _server.Dispose();
    }

    private void Serve(string name, string version, params string[] capabilities)
    {
        var declared = new JsonObject();
        foreach (var capability in capabilities)
        {
            // A platform declaration needs spec and schema, the schema hosted under the namespace's own authority.
            var host = capability.StartsWith("dev.ucp.", StringComparison.Ordinal) ? "https://ucp.dev" : "https://ucpintegration.com/ucp";
            declared[capability] = new JsonArray(new JsonObject
            {
                ["version"] = Version,
                ["spec"] = $"{host}/{Version}/specification/{capability}/",
                ["schema"] = $"{host}/{Version}/schemas/{capability}.json",
            });
        }

        var profile = new JsonObject
        {
            ["ucp"] = new JsonObject
            {
                ["version"] = version,
                ["services"] = new JsonObject(),
                ["capabilities"] = declared,
                ["payment_handlers"] = new JsonObject(),
            },
        };
        _server.Given(Request.Create().WithPath($"/profiles/{name}.json").UsingGet())
            .RespondWith(Response.Create().WithHeader("Content-Type", "application/json").WithBody(profile.ToJsonString()));
    }
}
