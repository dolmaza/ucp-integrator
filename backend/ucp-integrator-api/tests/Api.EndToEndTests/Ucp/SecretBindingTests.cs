using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>
/// Only an admin says where a secret may be sent. An integrator edits the connector, and so chooses the base URL and
/// the secret it authenticates with: if they could also choose the secret's hosts, they could read every secret.
/// </summary>
[Collection(UcpApiTestGroup.Name)]
public sealed class SecretBindingTests(UcpApiFactory factory)
{
    private static readonly string[] IntegratorHosts = ["integrator.example"];
    private static readonly string[] ShopHosts = ["Shop.Example", "shop.example:8443"];

    [Fact]
    public async Task AnIntegrator_StoresAndReplacesValues_ButCannotSayWhereASecretGoes()
    {
        using var integrator = await ClientForAsync("integrator@local.dev");
        using var admin = await factory.CreateAdminClientAsync();

        (await integrator.PutAsJsonAsync("/admin/secrets/binding-probe", new { value = "v1" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await HostsAsync(admin, "binding-probe")).Should().BeEmpty("a new secret is bound to no host");

        (await integrator.PutAsJsonAsync("/admin/secrets/binding-probe", new { value = "v2", allowedHosts = IntegratorHosts }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await integrator.PutAsJsonAsync("/admin/secrets/binding-probe", new { allowedHosts = IntegratorHosts }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await HostsAsync(admin, "binding-probe")).Should().BeEmpty();

        (await admin.PutAsJsonAsync("/admin/secrets/binding-probe", new { allowedHosts = ShopHosts }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await HostsAsync(admin, "binding-probe")).Should().Equal("shop.example", "shop.example:8443");

        // Rotating the value is the integrator's to do, and leaves the binding alone.
        (await integrator.PutAsJsonAsync("/admin/secrets/binding-probe", new { value = "v3" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await HostsAsync(admin, "binding-probe")).Should().Equal("shop.example", "shop.example:8443");
    }

    [Theory]
    [InlineData("https://shop.example")]
    [InlineData("shop.example/api")]
    [InlineData("*.shop.example")]
    public async Task AnAllowedHost_IsAHostName_NotAUrlOrAPattern(string host)
    {
        using var admin = await factory.CreateAdminClientAsync();

        using var response = await admin.PutAsJsonAsync("/admin/secrets/binding-shape", new { value = "v", allowedHosts = new[] { host } });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BindingASecretThatDoesNotExist_IsNotFound_AndAnEmptyRequestIsRefused()
    {
        using var admin = await factory.CreateAdminClientAsync();

        (await admin.PutAsJsonAsync("/admin/secrets/binding-missing", new { allowedHosts = ShopHosts }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.PutAsJsonAsync("/admin/secrets/binding-missing", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static async Task<IEnumerable<string>> HostsAsync(HttpClient admin, string name)
    {
        var secrets = (await admin.GetFromJsonAsync<JsonArray>("/admin/secrets"))!;
        return secrets.Single(s => (string)s!["name"]! == name)!["allowedHosts"]!.AsArray().Select(h => (string)h!);
    }

    private async Task<HttpClient> ClientForAsync(string email)
    {
        var client = factory.CreateSessionClient();
        var session = await client.LoginOrFailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }
}
