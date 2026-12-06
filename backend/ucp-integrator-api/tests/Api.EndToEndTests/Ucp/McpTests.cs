using System.Net;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>The shopping service over its MCP binding: the same operations as REST, as JSON-RPC tools.</summary>
[Collection(UcpApiTestGroup.Name)]
public sealed class McpTests(UcpApiFactory factory)
{
    private string Full => factory.Agents.UrlOf(AgentProfiles.Full);

    [Fact]
    public async Task TheProfile_DeclaresTheMcpBinding()
    {
        using var client = factory.CreateClient();

        var ucp = (await client.GetJsonAsync("/.well-known/ucp")).Body["ucp"]!;

        var mcp = ucp["services"]!["dev.ucp.shopping"]!.AsArray().Single(s => s!["transport"].Str() == "mcp")!;
        mcp["endpoint"].Str().Should().Be("https://agents.shop.test/ucp/mcp");
        mcp["schema"].Str().Should().Be("https://ucp.dev/2026-08-25/services/shopping/mcp.openrpc.json");
        mcp["version"].Str().Should().Be("2026-08-25");
    }

    [Fact]
    public async Task Initialize_NegotiatesTheProtocolVersion_AndNotificationsAreAccepted()
    {
        using var client = factory.CreateClient();

        var (response, body) = await client.CallAsync("initialize", new JsonObject
        {
            ["protocolVersion"] = "2025-06-18",
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "test-agent", ["version"] = "1.0" },
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body["result"]!["protocolVersion"].Str().Should().Be("2025-06-18");
        body["result"]!["capabilities"]!["tools"].Should().NotBeNull();

        var (notified, _) = await client.RpcAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
        notified.StatusCode.Should().Be(HttpStatusCode.Accepted);

        var (unknown, unknownBody) = await client.CallAsync("initialize", new JsonObject { ["protocolVersion"] = "1999-01-01" });
        unknown.StatusCode.Should().Be(HttpStatusCode.OK);
        unknownBody["result"]!["protocolVersion"].Str().Should().Be("2025-11-25");
    }

    [Fact]
    public async Task ToolsList_OffersTheOperationsOfTheConnectorsCapabilities()
    {
        using var client = factory.CreateClient();

        var (_, body) = await client.CallAsync("tools/list");

        var tools = body["result"]!["tools"]!.AsArray().Select(t => t!.AsObject()).ToList();
        tools.Select(t => t["name"].Str()).Should().BeEquivalentTo(
            "search_catalog", "lookup_catalog", "get_product", "create_cart", "get_cart", "update_cart", "cancel_cart",
            "create_checkout", "get_checkout", "update_checkout", "complete_checkout", "cancel_checkout", "get_order");
        var complete = tools.Single(t => t["name"].Str() == "complete_checkout");
        complete["inputSchema"]!["required"]!.AsArray().Select(r => r.Str()).Should().Equal("meta", "id", "checkout");
        complete["inputSchema"]!["properties"]!["meta"]!["required"]!.AsArray().Select(r => r.Str()).Should().Equal("ucp-agent", "idempotency-key");
        foreach (var changing in new[] { "create_cart", "update_cart", "cancel_cart", "create_checkout", "update_checkout", "cancel_checkout" })
        {
            tools.Single(t => t["name"].Str() == changing)["inputSchema"]!["properties"]!["meta"]!["required"]!.AsArray().Select(r => r.Str())
                .Should().Equal(["ucp-agent", "idempotency-key"], "{0} changes state", changing);
        }

        tools.Single(t => t["name"].Str() == "get_checkout")["inputSchema"]!["properties"]!["meta"]!["required"]!.AsArray().Select(r => r.Str())
            .Should().Equal("ucp-agent");
        bool Hint(string tool, string hint) => tools.Single(t => t["name"].Str() == tool)["annotations"]![hint]!.GetValue<bool>();
        Hint("get_order", "readOnlyHint").Should().BeTrue();
        Hint("update_checkout", "destructiveHint").Should().BeTrue("an update replaces the checkout whole");
        Hint("cancel_cart", "destructiveHint").Should().BeTrue();
        Hint("create_cart", "destructiveHint").Should().BeFalse();
        Hint("create_checkout", "idempotentHint").Should().BeFalse("a retry without the same key creates another checkout");
        Hint("complete_checkout", "idempotentHint").Should().BeFalse();
        Hint("update_cart", "idempotentHint").Should().BeTrue();
    }

    [Fact]
    public async Task SearchCatalog_ReturnsTheUcpPayloadAsStructuredContent()
    {
        using var client = factory.CreateClient();

        var (response, body) = await client.ToolAsync(Full, "search_catalog", new JsonObject { ["catalog"] = new JsonObject { ["query"] = "Saperavi" } });

        response.StatusCode.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var search = body.Structured();
        search.ShouldConform(UcpSchemas.SearchResponse);
        search["products"]!.AsArray().Should().NotBeEmpty();
        body["result"]!["isError"]!.GetValue<bool>().Should().BeFalse();
        JsonNode.Parse(body["result"]!["content"]![0]!["text"].Str())!["products"]!.AsArray().Count.Should().Be(search["products"]!.AsArray().Count);
    }

    [Fact]
    public async Task CartAndCheckout_RunTheSameFlowAsRest()
    {
        using var client = factory.CreateClient();

        var (_, created) = await client.ToolAsync(Full, "create_cart", new JsonObject
        {
            ["cart"] = new JsonObject { ["line_items"] = new JsonArray(new JsonObject { ["item"] = new JsonObject { ["id"] = "103" }, ["quantity"] = 3 }) },
        });
        var cart = created.Structured();
        cart.ShouldConform(UcpSchemas.Cart);
        cart.Total("subtotal").Should().Be(1950);
        var cartId = cart["id"].Str();

        var (_, updated) = await client.ToolAsync(Full, "update_cart", new JsonObject
        {
            ["id"] = cartId,
            ["cart"] = new JsonObject { ["line_items"] = new JsonArray(new JsonObject { ["item"] = new JsonObject { ["id"] = "103" }, ["quantity"] = 1 }) },
        });
        updated.Structured().Total("subtotal").Should().Be(650);

        var (_, converted) = await client.ToolAsync(Full, "create_checkout", new JsonObject
        {
            ["checkout"] = new JsonObject { ["cart_id"] = cartId, ["line_items"] = new JsonArray() },
        });
        var checkout = converted.Structured();
        checkout["status"].Str().Should().Be("incomplete");
        var checkoutId = checkout["id"].Str();

        var (_, read) = await client.ToolAsync(Full, "get_checkout", new JsonObject { ["id"] = checkoutId });
        read.Structured()["id"].Str().Should().Be(checkoutId);

        var key = Guid.NewGuid().ToString();
        var (_, canceled) = await client.ToolAsync(Full, "cancel_checkout", new JsonObject { ["id"] = checkoutId }, key);
        canceled.Structured()["status"].Str().Should().Be("canceled");

        // A retry with the same key replays the answer under the retry's own JSON-RPC id.
        var (_, replayed) = await client.ToolAsync(Full, "cancel_checkout", new JsonObject { ["id"] = checkoutId }, key);
        replayed.Structured().ToJsonString().Should().Be(canceled.Structured().ToJsonString());
        replayed["id"]!.GetValue<int>().Should().NotBe(canceled["id"]!.GetValue<int>());

        var (_, gone) = await client.ToolAsync(Full, "cancel_cart", new JsonObject { ["id"] = cartId }, Guid.NewGuid().ToString());
        gone.Structured()["id"].Str().Should().Be(cartId);
    }

    [Fact]
    public async Task AMissingResource_IsABusinessOutcome_WithMessages()
    {
        using var client = factory.CreateClient();

        var (response, body) = await client.ToolAsync(Full, "get_cart", new JsonObject { ["id"] = "no-such-cart" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var outcome = body.Structured();
        outcome.ShouldConform(UcpSchemas.ErrorResponse);
        outcome["messages"]![0]!["code"].Str().Should().Be("not_found");
    }

    [Fact]
    public async Task AnUnsupportedAgentVersion_IsANegotiationError_WithTheRestStatus()
    {
        using var client = factory.CreateClient();

        var (response, body) = await client.ToolAsync(
            factory.Agents.UrlOf(AgentProfiles.OldVersion), "search_catalog", new JsonObject { ["catalog"] = new JsonObject { ["query"] = "Saperavi" } });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["error"]!["code"]!.GetValue<int>().Should().Be(-32001);
        body["error"]!["data"]!["code"].Str().Should().Be("version_unsupported");
    }

    [Fact]
    public async Task ACallWithoutAnAgent_IsRefused()
    {
        using var client = factory.CreateClient();

        var (response, body) = await client.CallAsync("tools/call", new JsonObject
        {
            ["name"] = "search_catalog",
            ["arguments"] = new JsonObject { ["catalog"] = new JsonObject { ["query"] = "Saperavi" } },
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        body["error"]!["code"]!.GetValue<int>().Should().Be(-32001);
        body["error"]!["data"]!["code"].Str().Should().Be("invalid_profile_url");
    }

    [Theory]
    [InlineData("no_such_tool", "{}")]
    [InlineData("get_checkout", "{}")]
    [InlineData("create_cart", "{\"cart\": []}")]
    [InlineData("complete_checkout", "{\"id\": \"x\", \"checkout\": {}}")]
    [InlineData("create_checkout", "{\"checkout\": {}}")]
    [InlineData("update_cart", "{\"id\": \"x\", \"cart\": {}}")]
    public async Task BadToolArguments_AreInvalidParams(string tool, string arguments)
    {
        using var client = factory.CreateClient();

        // No key is sent: for the state-changing tools that is itself what is wrong with the arguments.
        var (response, body) = await client.ToolAsync(Full, tool, JsonNode.Parse(arguments)!.AsObject(), UcpJsonClient.NoKey);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body["error"]!["code"]!.GetValue<int>().Should().Be(-32602, body.ToJsonString());
    }

    [Fact]
    public async Task MalformedMessages_AreJsonRpcErrors()
    {
        using var client = factory.CreateClient();
        using var content = new StringContent("{not json", System.Text.Encoding.UTF8, "application/json");

        var parse = await client.PostAsync(McpJsonClient.Endpoint, content);
        parse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonNode.Parse(await parse.Content.ReadAsStringAsync())!["error"]!["code"]!.GetValue<int>().Should().Be(-32700);

        var (batch, batchBody) = await client.RpcAsync(new JsonArray(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "ping" }));
        batch.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        batchBody["error"]!["code"]!.GetValue<int>().Should().Be(-32600);

        var (_, unknown) = await client.CallAsync("resources/list");
        unknown["error"]!["code"]!.GetValue<int>().Should().Be(-32601);

        (await client.GetAsync(McpJsonClient.Endpoint)).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task ABrowserFromAnotherOrigin_IsRefused()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", "https://evil.example");

        var (response, _) = await client.CallAsync("tools/list");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
