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
    public const string OtherOrders = "other-orders";

    private const string Version = "2026-08-25";

    private readonly WireMockServer _server = WireMockServer.Start();

    public AgentProfiles()
    {
        Serve(Full, Version,
            "dev.ucp.shopping.checkout", "dev.ucp.shopping.cart", "dev.ucp.shopping.catalog.search", "dev.ucp.shopping.catalog.lookup",
            "dev.ucp.shopping.order", "dev.ucp.shopping.fulfillment", "dev.ucp.shopping.discount",
            "com.ucpintegration.shopping.buyer_identity", "com.ucpintegration.shopping.address_details");
        Serve(OtherOrders, Version, "dev.ucp.shopping.checkout", "dev.ucp.shopping.order");
        Serve(CatalogOnly, Version, "dev.ucp.shopping.catalog.search", "dev.ucp.shopping.catalog.lookup");
        Serve(NoExtensions, Version, "dev.ucp.shopping.checkout", "dev.ucp.shopping.cart");
        Serve(OldVersion, "2025-01-01", "dev.ucp.shopping.checkout");

        // The stand-in server answers its first request slowly (it compiles its pipeline then), slower on a busy
        // machine than the gateway waits for a profile. That request is made here, not by the first test.
        using var warmUp = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var first = warmUp.GetAsync(new Uri(UrlOf(Full))).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Serves a profile named <paramref name="name"/> that negotiates AP2 mandates along with checkout, and publishes
    /// <paramref name="keys"/>, the platform keys its mandates are signed with.
    /// </summary>
    public void ServeAp2(string name, params JsonObject[] keys) => Serve(
        name,
        Version,
        new JsonArray([.. keys.Select(k => (JsonNode)k.DeepClone())]),
        "dev.ucp.shopping.checkout", "dev.ucp.shopping.fulfillment", "dev.ucp.common.payment.ap2_mandate");

    /// <summary>Serves, under the name of an AP2 profile, the same profile without the AP2 capability.</summary>
    public void ServeWithoutAp2(string name, params JsonObject[] keys) => Serve(
        name,
        Version,
        new JsonArray([.. keys.Select(k => (JsonNode)k.DeepClone())]),
        "dev.ucp.shopping.checkout", "dev.ucp.shopping.fulfillment");

    public string UrlOf(string profile) => $"{_server.Url}/profiles/{profile}.json";

    /// <summary>Serves a full-capability profile named <paramref name="name"/> that publishes <paramref name="keys"/>.</summary>
    public void ServeWithKeys(string name, params JsonObject[] keys) => Serve(
        name,
        Version,
        new JsonArray([.. keys.Select(k => (JsonNode)k.DeepClone())]),
        "dev.ucp.shopping.checkout", "dev.ucp.shopping.cart", "dev.ucp.shopping.catalog.search", "dev.ucp.shopping.catalog.lookup");

    public void Dispose()
    {
        _server.Stop();
        _server.Dispose();
    }

    private void Serve(string name, string version, params string[] capabilities) => Serve(name, version, keys: null, capabilities);

    private void Serve(string name, string version, JsonArray? keys, params string[] capabilities)
    {
        var declared = new JsonObject();
        foreach (var capability in capabilities)
        {
            // A platform declaration needs spec and schema, the schema hosted under the namespace's own authority.
            var host = capability.StartsWith("dev.ucp.", StringComparison.Ordinal) ? "https://ucp.dev" : "https://ucpintegration.com/ucp";
            var declaration = new JsonObject
            {
                ["version"] = Version,
                ["spec"] = $"{host}/{Version}/specification/{capability}/",
                ["schema"] = $"{host}/{Version}/schemas/{capability}.json",
            };
            if (capability == "dev.ucp.shopping.order")
            {
                // Where the business sends order events (order.md); nothing listens, as the API tests run no Worker.
                declaration["config"] = new JsonObject { ["webhook_url"] = $"{_server.Url}/webhooks/{name}/orders" };
            }

            if (capability == "dev.ucp.common.payment.ap2_mandate")
            {
                declaration["extends"] = "dev.ucp.shopping.checkout";
            }

            declared[capability] = new JsonArray(declaration);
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
        if (keys is not null)
        {
            profile["keys"] = keys;
        }

        // A stable id per name, so serving a name again replaces its profile (an agent rotating keys).
        var id = new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)).AsSpan(0, 16));
        _server.Given(Request.Create().WithPath($"/profiles/{name}.json").UsingGet()).WithGuid(id)
            .RespondWith(Response.Create().WithHeader("Content-Type", "application/json").WithBody(profile.ToJsonString()));
    }
}
