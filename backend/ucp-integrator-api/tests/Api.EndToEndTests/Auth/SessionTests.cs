using System.Net;
using System.Net.Http.Json;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;

namespace UcpIntegrator.Api.EndToEndTests.Auth;

[Collection(ApiTestGroup.Name)]
public sealed class SessionTests(ApiFactory factory)
{
    private const string Me = "/admin/auth/me";
    private const string Refresh = "/admin/auth/refresh";

    [Fact]
    public async Task Me_WithAccessToken_ReturnsProfile()
    {
        using var client = factory.CreateSessionClient();
        var session = await client.LoginOrFailAsync("viewer@local.dev");

        using var response = await client.GetWithTokenAsync(Me, session.AccessToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var profile = await response.Content.ReadFromJsonAsync<ProfileBody>();
        profile!.Email.Should().Be("viewer@local.dev");
        profile.Roles.Should().Equal("Viewer");
    }

    [Theory]
    [InlineData(Me)]
    [InlineData(ProbeEndpoints.FallbackPolicyRoute)]
    [InlineData(ProbeEndpoints.DefaultPolicyRoute)]
    public async Task ProtectedEndpoints_WithoutToken_Return401(string path)
    {
        using var client = factory.CreateSessionClient();

        using var response = await client.GetWithTokenAsync(path, accessToken: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_WithTamperedToken_Returns401()
    {
        using var client = factory.CreateSessionClient();
        var session = await client.LoginOrFailAsync("viewer@local.dev");

        using var response = await client.GetWithTokenAsync(Me, session.AccessToken[..^4] + "AAAA");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_RotatesTheCookieAndIssuesAWorkingAccessToken()
    {
        using var client = factory.CreateSessionClient();
        await client.LoginOrFailAsync("admin@local.dev");

        using var refreshed = await client.PostEmptyAsync(Refresh);

        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = await refreshed.Content.ReadFromJsonAsync<SessionBody>();
        using var me = await client.GetWithTokenAsync(Me, session!.AccessToken);
        me.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_ReplayingAConsumedToken_RevokesTheWholeFamily()
    {
        using var victim = factory.CreateSessionClient();
        using var login = await victim.LoginAsync("admin@local.dev", AuthClientExtensions.DevPassword);
        var stolenCookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        using var legitimateRotation = await victim.PostEmptyAsync(Refresh);
        legitimateRotation.StatusCode.Should().Be(HttpStatusCode.OK);

        using var attacker = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var replay = new HttpRequestMessage(HttpMethod.Post, new Uri(Refresh, UriKind.Relative));
        replay.Headers.Add("Cookie", stolenCookie);
        using var replayed = await attacker.SendAsync(replay);

        replayed.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var victimNext = await victim.PostEmptyAsync(Refresh);
        victimNext.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "reuse detection revokes every token in the family");
    }

    [Fact]
    public async Task Refresh_WithoutCookie_Returns401()
    {
        using var client = factory.CreateSessionClient();

        using var response = await client.PostEmptyAsync(Refresh);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_RevokesTheRefreshSession()
    {
        using var client = factory.CreateSessionClient();
        using var login = await client.LoginAsync("admin@local.dev", AuthClientExtensions.DevPassword);
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        using var logout = await client.PostEmptyAsync("/admin/auth/logout");

        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var other = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var reuse = new HttpRequestMessage(HttpMethod.Post, new Uri(Refresh, UriKind.Relative));
        reuse.Headers.Add("Cookie", cookie);
        (await other.SendAsync(reuse)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FullyAuthenticatedAdmin_PassesDefaultAndFallbackPolicies()
    {
        using var client = factory.CreateSessionClient();
        var session = await client.LoginOrFailAsync("viewer@local.dev");

        using var fallback = await client.GetWithTokenAsync(ProbeEndpoints.FallbackPolicyRoute, session.AccessToken);
        using var @default = await client.GetWithTokenAsync(ProbeEndpoints.DefaultPolicyRoute, session.AccessToken);

        fallback.StatusCode.Should().Be(HttpStatusCode.OK);
        @default.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
