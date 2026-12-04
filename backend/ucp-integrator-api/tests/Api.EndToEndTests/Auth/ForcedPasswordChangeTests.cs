using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;

namespace UcpIntegrator.Api.EndToEndTests.Auth;

[Collection(ApiTestGroup.Name)]
public sealed class ForcedPasswordChangeTests(ApiFactory factory)
{
    [Fact]
    public async Task AccountOwingAPasswordChange_IsConfinedToTheChangeEndpoints()
    {
        using var client = factory.CreateSessionClient();
        var session = await client.LoginOrFailAsync("firstrun@local.dev");

        session.Profile.MustChangePassword.Should().BeTrue();
        (await client.GetWithTokenAsync("/admin/auth/me", session.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetWithTokenAsync(ProbeEndpoints.FallbackPolicyRoute, session.AccessToken)).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
        (await client.GetWithTokenAsync(ProbeEndpoints.DefaultPolicyRoute, session.AccessToken)).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task BootstrapAdmin_ChangesPassword_ThenGetsFullAccessAndOldSessionsEnd()
    {
        using var client = factory.CreateSessionClient();
        var first = await client.LoginOrFailAsync(ApiFactory.BootstrapAdminEmail, ApiFactory.BootstrapAdminPassword);
        first.Profile.MustChangePassword.Should().BeTrue();
        first.Profile.Roles.Should().Equal("Admin");
        using var otherDevice = factory.CreateSessionClient();
        await otherDevice.LoginOrFailAsync(ApiFactory.BootstrapAdminEmail, ApiFactory.BootstrapAdminPassword);

        using var change = await ChangePasswordAsync(client, first.AccessToken, ApiFactory.BootstrapAdminPassword, "A-much-better-passphrase");

        change.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = await change.Content.ReadFromJsonAsync<SessionBody>();
        session!.Profile.MustChangePassword.Should().BeFalse();
        (await client.GetWithTokenAsync(ProbeEndpoints.FallbackPolicyRoute, session.AccessToken)).StatusCode
            .Should().Be(HttpStatusCode.OK);
        (await otherDevice.PostEmptyAsync("/admin/auth/refresh")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.LoginAsync(ApiFactory.BootstrapAdminEmail, ApiFactory.BootstrapAdminPassword)).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("Wrong-current-password", "A-much-better-passphrase")]
    [InlineData(AuthClientExtensions.DevPassword, "short")]
    [InlineData(AuthClientExtensions.DevPassword, AuthClientExtensions.DevPassword)]
    public async Task ChangePassword_WithInvalidInput_Returns400(string current, string next)
    {
        using var client = factory.CreateSessionClient();
        var session = await client.LoginOrFailAsync("viewer@local.dev");

        using var response = await ChangePasswordAsync(client, session.AccessToken, current, next);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static async Task<HttpResponseMessage> ChangePasswordAsync(HttpClient client, string accessToken, string current, string next)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/admin/auth/change-password", UriKind.Relative))
        {
            Content = JsonContent.Create(new { currentPassword = current, newPassword = next }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await client.SendAsync(request);
    }
}
