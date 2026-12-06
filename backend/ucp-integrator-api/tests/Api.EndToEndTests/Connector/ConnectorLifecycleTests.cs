using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;

namespace UcpIntegrator.Api.EndToEndTests.Connector;

/// <summary>
/// The connector's whole life through the admin API: from the template, against a replayed mock shop, to
/// publish and rollback. One ordered test, because there is one connector per installation.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class ConnectorLifecycleTests(ApiFactory factory)
{
    private const string Connector = "/admin/connector";

    [Fact]
    public async Task Admin_TakesTheMockShopTemplateFromDraftToPublishedAndBack()
    {
        using var api = await ClientForAsync("admin@local.dev"); // integrator@ is locked out by LoginTests

        // Templates and the canonical contract.
        var templates = await api.GetFromJsonAsync<JsonArray>($"{Connector}/templates");
        templates!.Select(t => (string)t!["key"]!).Should().Contain("mock-shop");
        var operations = await api.GetFromJsonAsync<JsonArray>($"{Connector}/operations");
        operations.Should().HaveCount(20);
        operations![0]!["outputSchema"]!["type"]!.GetValue<string>().Should().Be("object");

        // Create from the template: version 1 is a draft that still needs its credential.
        using (var created = await api.PostAsJsonAsync(Connector, new { name = "Mock shop", templateKey = "mock-shop" }))
        {
            created.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var draft = await api.GetFromJsonAsync<JsonObject>($"{Connector}/versions/1");
        draft!["status"]!.GetValue<string>().Should().Be("draft");
        draft["problems"]!.AsArray().Should().BeEmpty();
        draft["missingSecrets"]!.AsArray().Select(s => (string)s!).Should().Equal("mock-shop-api-key");
        draft["manifest"]!["isComplete"]!.GetValue<bool>().Should().BeTrue();

        using (var again = await api.PostAsJsonAsync(Connector, new { name = "Second" }))
        {
            again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        // Without the credential the run fails before reaching the shop.
        var withoutSecret = await RunAsync(api, 1);
        withoutSecret["run"]!["passed"]!.GetValue<bool>().Should().BeFalse();
        withoutSecret["run"]!["results"]![0]!["failure"]!["code"]!.GetValue<string>().Should().Be("Auth.SecretMissing");

        using (var stored = await api.PutAsJsonAsync("/admin/secrets/mock-shop-api-key", new { value = RecordedShop.ApiKey }))
        {
            stored.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        (await api.GetStringAsync("/admin/secrets")).Should().Contain("mock-shop-api-key").And.NotContain(RecordedShop.ApiKey);

        // A stored secret goes nowhere until an admin lists the hosts it may be sent to.
        var unbound = await RunAsync(api, 1);
        unbound["run"]!["passed"]!.GetValue<bool>().Should().BeFalse();
        unbound["run"]!["results"]![0]!["failure"]!["code"]!.GetValue<string>().Should().Be("Auth.SecretNotBound");

        var shopHost = new Uri(factory.Shop.Url).Authority;
        using (var bound = await api.PutAsJsonAsync("/admin/secrets/mock-shop-api-key", new { allowedHosts = new[] { shopHost } }))
        {
            bound.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        var listed = await api.GetFromJsonAsync<JsonArray>("/admin/secrets");
        listed!.Single(s => (string)s!["name"]! == "mock-shop-api-key")!["allowedHosts"]!.AsArray().Select(h => (string)h!).Should().Equal(shopHost);

        // A passing full run marks the draft tested; the trace never shows the key.
        var tested = await RunAsync(api, 1);
        tested["run"]!["passed"]!.GetValue<bool>().Should().BeTrue(tested.ToJsonString());
        tested["run"]!["results"]!.AsArray().Should().HaveCount(20);
        tested["versionStatus"]!.GetValue<string>().Should().Be("tested");
        tested.ToJsonString().Should().NotContain(RecordedShop.ApiKey);

        (await api.PostAsync($"{Connector}/versions/1/publish", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var overview = await api.GetFromJsonAsync<JsonObject>(Connector);
        overview!["activeVersion"]!.GetValue<int>().Should().Be(1);
        overview["activeManifest"]!["isComplete"]!.GetValue<bool>().Should().BeTrue();

        // A published version is frozen; changes go through a new draft.
        var definition = draft["definition"]!.DeepClone().AsObject();
        definition["timeoutSeconds"] = 15;
        (await api.PutAsJsonAsync($"{Connector}/versions/1/definition", new { definitionRevision = 1, definition })).StatusCode
            .Should().Be(HttpStatusCode.Conflict);

        using (var started = await api.PostAsJsonAsync($"{Connector}/drafts", new { }))
        {
            started.StatusCode.Should().Be(HttpStatusCode.Created);
            (await started.Content.ReadFromJsonAsync<JsonObject>())!["number"]!.GetValue<int>().Should().Be(2);
        }

        using (var saved = await api.PutAsJsonAsync($"{Connector}/versions/2/definition", new { definitionRevision = 1, definition }))
        {
            saved.StatusCode.Should().Be(HttpStatusCode.OK);
            (await saved.Content.ReadFromJsonAsync<JsonObject>())!["definitionRevision"]!.GetValue<int>().Should().Be(2);
        }

        (await api.PutAsJsonAsync($"{Connector}/versions/2/definition", new { definitionRevision = 1, definition })).StatusCode
            .Should().Be(HttpStatusCode.Conflict, "the editor loaded a revision that is no longer current");

        // A single operation on the draft builds on the outputs recorded for version 1.
        var single = await RunAsync(api, 2, "order.get");
        single["run"]!["passed"]!.GetValue<bool>().Should().BeTrue(single.ToJsonString());
        single["versionStatus"]!.GetValue<string>().Should().Be("draft");

        (await RunAsync(api, 2))["versionStatus"]!.GetValue<string>().Should().Be("tested");
        (await api.PostAsync($"{Connector}/versions/2/publish", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await api.PostAsync($"{Connector}/versions/1/rollback", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await api.PostAsync($"{Connector}/versions/1/rollback", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var history = await api.GetFromJsonAsync<JsonObject>(Connector);
        history!["activeVersion"]!.GetValue<int>().Should().Be(1);
        var runs = await api.GetFromJsonAsync<JsonArray>($"{Connector}/versions/2/test-runs?limit=5");
        runs!.Select(r => (string)r!["kind"]!).Should().Equal("full", "operation");

        // Drafts can be thrown away.
        (await api.PostAsJsonAsync($"{Connector}/drafts", new { fromVersion = 1 })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await api.DeleteAsync($"{Connector}/versions/3")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await api.GetAsync($"{Connector}/versions/3")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Viewer_CanReadButNotChangeTheIntegration()
    {
        using var api = await ClientForAsync("viewer@local.dev");

        (await api.GetAsync($"{Connector}/operations")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await api.GetAsync("/admin/secrets")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await api.PostAsJsonAsync(Connector, new { name = "Shop" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await api.PostAsJsonAsync($"{Connector}/versions/1/test-runs", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await api.PutAsJsonAsync("/admin/secrets/x", new { value = "v" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await api.DeleteAsync("/admin/secrets/x")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("Bad Name")]
    [InlineData("-leading-dash")]
    public async Task Secrets_RejectInvalidNames(string name)
    {
        using var api = await ClientForAsync("admin@local.dev");

        using var response = await api.PutAsJsonAsync($"/admin/secrets/{Uri.EscapeDataString(name)}", new { value = "v" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static async Task<JsonObject> RunAsync(HttpClient api, int version, string? operationKey = null)
    {
        using var response = await api.PostAsJsonAsync($"{Connector}/versions/{version}/test-runs", new { operationKey });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private async Task<HttpClient> ClientForAsync(string email)
    {
        var client = factory.CreateSessionClient();
        var session = await client.LoginOrFailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }
}
