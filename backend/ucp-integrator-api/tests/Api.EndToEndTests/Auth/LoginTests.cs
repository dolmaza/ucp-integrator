using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;

namespace UcpIntegrator.Api.EndToEndTests.Auth;

[Collection(ApiTestGroup.Name)]
public sealed class LoginTests(ApiFactory factory)
{
    [Fact]
    public async Task Login_WithValidCredentials_ReturnsAccessTokenAndSetsHardenedRefreshCookie()
    {
        using var client = factory.CreateSessionClient();

        using var response = await client.LoginAsync("admin@local.dev", AuthClientExtensions.DevPassword);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = await response.Content.ReadFromJsonAsync<SessionBody>();
        session!.AccessToken.Should().NotBeNullOrWhiteSpace();
        session.Profile.Roles.Should().Equal("Admin");
        session.Profile.MustChangePassword.Should().BeFalse();

        var cookie = response.Headers.GetValues("Set-Cookie").Single();
        cookie.Should().StartWith("__Secure-ucp_admin_rt=")
            .And.Contain("path=/admin/auth")
            .And.Contain("secure")
            .And.Contain("samesite=strict")
            .And.Contain("httponly");
        (await response.Content.ReadAsStringAsync()).Should().NotContainEquivalentOf("refresh");
    }

    [Fact]
    public async Task Login_UnknownEmailAndWrongPassword_AreIndistinguishable()
    {
        using var client = factory.CreateSessionClient();

        using var unknown = await client.LoginAsync("nobody@local.dev", "Whatever-Password-1");
        using var wrong = await client.LoginAsync("viewer@local.dev", "Wrong-Password-123");

        unknown.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var unknownProblem = await unknown.Content.ReadFromJsonAsync<ProblemDetails>();
        var wrongProblem = await wrong.Content.ReadFromJsonAsync<ProblemDetails>();
        unknownProblem!.Title.Should().Be(wrongProblem!.Title);
    }

    [Fact]
    public async Task Login_AfterFiveFailures_LocksTheAccountEvenForTheCorrectPassword()
    {
        using var client = factory.CreateSessionClient();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var _ = await client.LoginAsync("integrator@local.dev", "Wrong-Password-123");
        }

        using var response = await client.LoginAsync("integrator@local.dev", AuthClientExtensions.DevPassword);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WithMalformedInput_ReturnsValidationProblem()
    {
        using var client = factory.CreateSessionClient();

        using var response = await client.LoginAsync("not-an-email", "");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Responses_CarrySecurityHeaders()
    {
        using var client = factory.CreateSessionClient();

        using var response = await client.LoginAsync("nobody@local.dev", "Whatever-Password-1");

        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
        response.Headers.GetValues("Content-Security-Policy").Single().Should().Contain("frame-ancestors 'none'");
    }
}
