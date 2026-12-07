using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;
using UcpIntegrator.Api.EndToEndTests.Ucp;

namespace UcpIntegrator.Api.EndToEndTests.Monitoring;

/// <summary>Every agent call is audited, masked, over both transports; reveals are Admin-only and recorded (ADR-0018).</summary>
[Collection(UcpApiTestGroup.Name)]
public sealed class MonitoringTests(UcpApiFactory factory)
{
    [Fact]
    public async Task ACheckoutCall_IsAuditedMasked_AndOnlyAnAdminRevealsIt_WithARecord()
    {
        using var agent = factory.CreateAgentClient();
        var requestId = $"req-{Guid.NewGuid():N}";
        agent.DefaultRequestHeaders.Add("Request-Id", requestId);
        var (created, checkout) = await agent.PostJsonAsync("/ucp/v1/checkout-sessions", new
        {
            line_items = new[] { new { item = new { id = "101" }, quantity = 1 } },
            buyer = new { email = "nino@example.ge", first_name = "Nino", last_name = "Beridze", phone_number = "+995555123456" },
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, checkout.ToJsonString());

        using var admin = await factory.CreateAdminClientAsync();
        var summary = await EventuallyAsync(admin, $"/admin/audit?q={requestId}");
        summary["operation"].Str().Should().Be("create_checkout");
        summary["transport"].Str().Should().Be("rest");
        summary["outcome"].Str().Should().Be("success");
        summary["statusCode"]!.GetValue<int>().Should().Be(201);
        summary["resourceId"].Str().Should().Be(checkout["id"].Str());
        summary["resourceStatus"].Str().Should().Be("incomplete");
        summary["agentProfileUrl"].Str().Should().Be(factory.Agents.UrlOf(AgentProfiles.Full));

        var id = summary["id"].Str();
        var entry = (await admin.GetFromJsonAsync<JsonObject>($"/admin/audit/{id}"))!;
        entry["revealable"]!.GetValue<bool>().Should().BeTrue();
        var masked = entry["requestMasked"].Str() + entry["responseMasked"].Str();
        masked.Should().NotContain("Beridze").And.NotContain("555123456").And.NotContain("nino@");

        using (var viewer = factory.CreateSessionClient())
        {
            var session = await viewer.LoginOrFailAsync("viewer@local.dev");
            viewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
            (await viewer.GetAsync(new Uri($"/admin/audit/{id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
            (await viewer.PostEmptyAsync($"/admin/audit/{id}/reveal")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        using var reveal = await admin.PostEmptyAsync($"/admin/audit/{id}/reveal");
        reveal.StatusCode.Should().Be(HttpStatusCode.OK);
        var revealed = (await reveal.Content.ReadFromJsonAsync<JsonObject>())!;
        revealed["request"].Str().Should().Contain("Beridze").And.Contain("995555123456");

        var after = (await admin.GetFromJsonAsync<JsonObject>($"/admin/audit/{id}"))!;
        after["reveals"]!.AsArray().Should().ContainSingle().Which!["adminEmail"].Str().Should().Be("admin@local.dev");
    }

    [Fact]
    public async Task AnMcpCall_IsAuditedUnderTheSameOperationName_AndTheDashboardCountsIt()
    {
        using var client = factory.CreateClient();
        var requestId = $"req-{Guid.NewGuid():N}";
        client.DefaultRequestHeaders.Add("Request-Id", requestId);
        var (response, body) = await client.ToolAsync(
            factory.Agents.UrlOf(AgentProfiles.Full), "search_catalog", new JsonObject { ["catalog"] = new JsonObject { ["query"] = "Saperavi" } });
        response.StatusCode.Should().Be(HttpStatusCode.OK, body.ToJsonString());

        using var admin = await factory.CreateAdminClientAsync();
        var summary = await EventuallyAsync(admin, $"/admin/audit?q={requestId}");
        summary["operation"].Str().Should().Be("search_catalog");
        summary["transport"].Str().Should().Be("mcp");

        var dashboard = (await admin.GetFromJsonAsync<JsonObject>("/admin/monitoring/summary?window=1h"))!;
        dashboard["totals"]!["requests"]!.GetValue<int>().Should().BePositive();
        dashboard["byTransport"]!.AsArray().Select(t => t!["key"].Str()).Should().Contain("mcp");
        dashboard["series"]!.AsArray().Should().HaveCount(60);

        (await admin.GetAsync(new Uri("/admin/monitoring/summary?window=3d", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.GetFromJsonAsync<JsonObject>("/admin/monitoring/alerts"))!["windowMinutes"]!.GetValue<int>().Should().Be(15);
    }

    [Fact]
    public async Task TheAuditLog_NeedsASignedInAdmin()
    {
        using var anonymous = factory.CreateClient();

        (await anonymous.GetAsync(new Uri("/admin/audit", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonymous.GetAsync(new Uri("/admin/monitoring/summary", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AShoppersDataRequest_IsForAdmins_NamesAShopper_AndIsLoggedWithoutThePhone()
    {
        // Security review L8: an access or erasure request had to be handled by hand in the database.
        using var admin = await factory.CreateAdminClientAsync();

        (await admin.PostAsJsonAsync("/admin/shopper-data/export", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PostAsJsonAsync("/admin/shopper-data/export", new { phone = "not a phone" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PostAsJsonAsync("/admin/shopper-data/export", new { phone = "+995555987654" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.PostAsJsonAsync("/admin/shopper-data/erase", new { customerRef = $"nobody-{Guid.NewGuid():N}" })).StatusCode
            .Should().Be(HttpStatusCode.NotFound);

        var log = await admin.GetStringAsync("/admin/admin-actions?action=shopper_data.export");
        log.Should().Contain("shopper_data.export").And.NotContain("555987654", "the log holds the phone masked");
        (await admin.GetStringAsync("/admin/admin-actions?action=shopper_data.erase")).Should().Contain("nobody-");

        using var viewer = factory.CreateSessionClient();
        var session = await viewer.LoginOrFailAsync("viewer@local.dev");
        viewer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.AccessToken);
        (await viewer.PostAsJsonAsync("/admin/shopper-data/export", new { phone = "+995555987654" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await viewer.PostAsJsonAsync("/admin/shopper-data/erase", new { phone = "+995555987654" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AnAdmin_SeesWhichMasterKeySealsWhat_AndCanResealUnderTheCurrentOne()
    {
        // Security review M8: sealed values name their key, and there is a re-seal for a rotation.
        using var admin = await factory.CreateAdminClientAsync();
        var name = $"m8-{Guid.NewGuid():N}";
        (await admin.PutAsJsonAsync($"/admin/secrets/{name}", new { value = "v", allowedHosts = (string[])["shop.example"] })).EnsureSuccessStatusCode();

        var status = (await admin.GetFromJsonAsync<JsonObject>("/admin/master-key"))!;
        var current = status["currentKeyId"].Str();
        current.Should().MatchRegex("^[0-9a-f]{8}$");
        var vault = status["stores"]!.AsArray().Single(s => s!["store"].Str() == "vault_secrets")!;
        vault["byKey"]![current]!.GetValue<long>().Should().BeGreaterThan(0);
        status["stores"]!.AsArray().Select(s => s!["store"].Str()).Should().Contain("identity_links.sealed_profile").And.Contain("audit_entries.request_sealed");
        status["stale"]!.GetValue<long>().Should().Be(0, "one key has sealed everything here");

        var report = await (await admin.PostAsync("/admin/master-key/reseal", null)).Content.ReadFromJsonAsync<JsonObject>();
        report!["resealed"]!.GetValue<long>().Should().Be(0);
        report["unreadable"]!.GetValue<long>().Should().Be(0);
        (await admin.GetStringAsync("/admin/admin-actions?action=master_key.reseal")).Should().Contain("master_key.reseal");

        using var viewer = factory.CreateSessionClient();
        var session = await viewer.LoginOrFailAsync("viewer@local.dev");
        viewer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.AccessToken);
        (await viewer.GetAsync("/admin/master-key")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await viewer.PostAsync("/admin/master-key/reseal", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task WhatAnAdminDoes_IsLogged_WithoutItsSecrets_AndTheLogCannotBeChanged()
    {
        // Security review M7: nothing recorded who changed the policy, the payment settings or a secret.
        using var admin = await factory.CreateAdminClientAsync();
        var name = $"m7-{Guid.NewGuid():N}";
        const string value = "s3cr3t-value-that-must-not-be-logged";
        (await admin.PutAsJsonAsync($"/admin/secrets/{name}", new { value, allowedHosts = (string[])["shop.example"] })).EnsureSuccessStatusCode();

        var raw = await admin.GetStringAsync("/admin/admin-actions?action=secret.set");
        raw.Should().NotContain(value);
        var entry = JsonNode.Parse(raw)!.AsArray().First(a => a!["target"].Str() == name)!;
        entry["succeeded"]!.GetValue<bool>().Should().BeTrue();
        entry["adminId"].Str().Should().NotBeNullOrEmpty();
        entry["adminEmail"].Str().Should().Contain("@");
        entry["details"].Str().Should().Contain("valueChanged").And.Contain("shop.example");

        // A failed attempt is in the log too, and so is a sign-in that did not work.
        using (var anonymous = factory.CreateSessionClient())
        {
            var email = $"nobody-{Guid.NewGuid():N}@test.local";
            (await anonymous.LoginAsync(email, "Wrong-Passw0rd!")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            var logins = (await admin.GetFromJsonAsync<JsonArray>("/admin/admin-actions?action=admin.login"))!;
            var failed = logins.First(a => a!["target"].Str() == email)!;
            failed["succeeded"]!.GetValue<bool>().Should().BeFalse();
            failed["errorCode"].Str().Should().NotBeNullOrEmpty();
            failed["adminId"].Should().BeNull();
        }

        using (var viewer = factory.CreateSessionClient())
        {
            var session = await viewer.LoginOrFailAsync("viewer@local.dev");
            viewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
            (await viewer.GetAsync(new Uri("/admin/admin-actions", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // Append-only: the database refuses to change or remove a row, whoever asks.
        await using var connection = new NpgsqlConnection(factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("Database"));
        await connection.OpenAsync();
        foreach (var statement in new[] { "update admin_actions set succeeded = false", "delete from admin_actions", "truncate admin_actions" })
        {
            await using var command = new NpgsqlCommand(statement, connection);
            var refused = await command.Invoking(c => c.ExecuteNonQueryAsync()).Should().ThrowAsync<PostgresException>(statement);
            refused.Which.MessageText.Should().Contain("append-only");
        }
    }

    /// <summary>The audit log is written in the background: wait for the entry to land.</summary>
    private static async Task<JsonObject> EventuallyAsync(HttpClient admin, string path)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var page = (await admin.GetFromJsonAsync<JsonObject>(path))!;
            if (page["items"]!.AsArray() is [{ } first, ..])
            {
                return first.AsObject();
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"No audit entry appeared for {path}.");
    }
}
