using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using UcpIntegrator.Api.EndToEndTests.Ucp;

namespace UcpIntegrator.Api.EndToEndTests.Linking;

/// <summary>
/// Identity linking end to end (ADR-0015): an agent sends the shopper to the hosted sign-in, the shopper proves their
/// phone with a texted code and allows the agent, the agent swaps the code for tokens and checks out as that buyer.
/// </summary>
[Collection(LinkingApiTestGroup.Name)]
public sealed partial class IdentityLinkingTests(LinkingApiFactory factory)
{
    private const string Checkouts = "/ucp/v1/checkout-sessions";
    private const string Callback = "https://assistant.test/callback";
    private const string Issuer = "https://agents.shop.test";
    private const string Scope = "dev.ucp.shopping.checkout:manage";

    [Fact]
    public async Task AShopperLinksTheirAccount_AndTheAgentChecksOutAsThem()
    {
        using var admin = await factory.CreateAdminClientAsync();
        using var anonymous = factory.CreateClient();

        // Switched off, the store offers no authorization server and no linking.
        var (off, offSettings) = await admin.PutJsonAsync("/admin/identity-linking", Settings(await RevisionAsync(admin), enabled: false));
        off.StatusCode.Should().Be(HttpStatusCode.OK, offSettings.ToJsonString());
        offSettings["status"]!["active"]!.GetValue<bool>().Should().BeFalse();
        (await anonymous.GetAsync("/.well-known/oauth-authorization-server")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await anonymous.GetStringAsync("/.well-known/ucp")).Should().NotContain("dev.ucp.common.identity_linking");

        var (saved, settings) = await admin.PutJsonAsync("/admin/identity-linking", Settings(offSettings["revision"]!.GetValue<int>(), enabled: true));
        saved.StatusCode.Should().Be(HttpStatusCode.OK, settings.ToJsonString());
        settings["status"]!["active"]!.GetValue<bool>().Should().BeTrue(settings.ToJsonString());
        settings["status"]!["savedAddresses"]!.GetValue<bool>().Should().BeTrue();

        var metadata = (await anonymous.GetFromJsonAsync<JsonObject>("/.well-known/oauth-authorization-server"))!;
        metadata["issuer"].Str().Should().Be(Issuer);
        metadata["authorization_endpoint"].Str().Should().Be(Issuer + "/oauth/authorize");
        metadata["code_challenge_methods_supported"]!.AsArray().Select(m => m.Str()).Should().Equal("S256");
        metadata["authorization_response_iss_parameter_supported"]!.GetValue<bool>().Should().BeTrue();
        metadata["scopes_supported"]!.AsArray().Select(m => m.Str()).Should().Contain(Scope);
        (await anonymous.GetFromJsonAsync<JsonObject>("/.well-known/oauth-protected-resource"))!["authorization_servers"]![0].Str().Should().Be(Issuer);
        (await anonymous.GetStringAsync("/.well-known/ucp")).Should().Contain("dev.ucp.common.identity_linking");

        // The admin registers the agent's client.
        using var agent = factory.CreateAgentClient();
        (await agent.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode.Should().Be(HttpStatusCode.Created);
        var agentId = await AgentIdAsync(admin, AgentProfiles.Full);
        var (registered, credentials) = await admin.PostJsonAsync("/admin/identity-linking/clients", new
        {
            agentId, name = "Test assistant", redirectUris = new[] { Callback }, confidential = true,
        });
        registered.StatusCode.Should().Be(HttpStatusCode.Created, credentials.ToJsonString());
        var clientId = credentials["client"]!["id"].Str().Replace("-", string.Empty, StringComparison.Ordinal);
        var secret = credentials["secret"].Str();

        // The shopper signs in.
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var redirect = await SignInAsync(clientId, verifier, state: "s-123");
        var query = QueryHelpers.ParseQuery(new Uri(redirect).Query);
        redirect.Should().StartWith(Callback + "?");
        query["state"].ToString().Should().Be("s-123");
        query["iss"].ToString().Should().Be(Issuer);
        var code = query["code"].ToString();

        // The agent swaps the code for tokens; a wrong verifier is refused first.
        (await TokenAsync(clientId, secret, ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback),
            ("code_verifier", Base64Url(RandomNumberGenerator.GetBytes(32))))).Response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var (issued, tokens) = await TokenAsync(clientId, secret,
            ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", verifier));
        issued.StatusCode.Should().Be(HttpStatusCode.OK, tokens.ToJsonString());
        issued.Headers.CacheControl!.NoStore.Should().BeTrue();
        tokens["token_type"].Str().Should().Be("Bearer");
        tokens["scope"].Str().Should().Be(Scope);
        var access = tokens["access_token"].Str();
        var refresh = tokens["refresh_token"].Str();

        // Checking out as the linked buyer: their details are filled in and their saved address is offered.
        using var linked = factory.CreateAgentClient();
        linked.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var (created, checkout) = await linked.PostJsonAsync(Checkouts, CheckoutTests.Body(fulfillment: new { methods = new[] { new { type = "shipping" } } }));
        created.StatusCode.Should().Be(HttpStatusCode.Created, checkout.ToJsonString());
        checkout["buyer"]!["email"].Str().Should().Be("nino@example.ge");
        var destinations = checkout["fulfillment"]!["methods"]![0]!["destinations"]!.AsArray();
        var savedId = destinations.Select(d => d!["id"].Str()).SingleOrDefault(id => id.StartsWith("saved_", StringComparison.Ordinal));
        savedId.Should().NotBeNull(checkout.ToJsonString());

        var (picked, withSaved) = await linked.PutJsonAsync($"{Checkouts}/{checkout["id"].Str()}", CheckoutTests.Body(fulfillment: new
        {
            methods = new[] { new { type = "shipping", selected_destination_id = savedId } },
        }));
        picked.StatusCode.Should().Be(HttpStatusCode.OK, withSaved.ToJsonString());
        withSaved["fulfillment"]!["methods"]![0]!["groups"]![0]!["options"]!.AsArray().Should().NotBeEmpty(withSaved.ToJsonString());

        // Over MCP the token rides on the same HTTP Authorization header.
        var (overMcp, mcpBody) = await linked.ToolAsync(factory.Agents.UrlOf(AgentProfiles.Full), "create_checkout",
            new JsonObject { ["checkout"] = System.Text.Json.JsonSerializer.SerializeToNode(CheckoutTests.Body()) });
        overMcp.StatusCode.Should().Be(HttpStatusCode.OK, mcpBody.ToJsonString());
        mcpBody.Structured()["buyer"]!["email"].Str().Should().Be("nino@example.ge");

        // A token is honoured only from the agent it was issued to, and a bad one is refused with a challenge.
        using var otherAgent = factory.CreateAgentClient(AgentProfiles.OtherOrders);
        otherAgent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var (stranger, strangerBody) = await otherAgent.PostJsonAsync(Checkouts, CheckoutTests.Body());
        stranger.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        strangerBody["messages"]![0]!["code"].Str().Should().Be("identity_required");
        stranger.Headers.WwwAuthenticate.ToString().Should().Contain("Bearer").And.Contain("resource_metadata");
        var (mcpStranger, mcpStrangerBody) = await otherAgent.ToolAsync(factory.Agents.UrlOf(AgentProfiles.OtherOrders), "create_checkout",
            new JsonObject { ["checkout"] = System.Text.Json.JsonSerializer.SerializeToNode(CheckoutTests.Body()) });
        mcpStranger.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        mcpStrangerBody["error"]!["data"]!["code"].Str().Should().Be("identity_required");
        mcpStranger.Headers.WwwAuthenticate.ToString().Should().Contain("Bearer");

        // The refresh token rotates.
        var (rotated, next) = await TokenAsync(clientId, secret, ("grant_type", "refresh_token"), ("refresh_token", refresh));
        rotated.StatusCode.Should().Be(HttpStatusCode.OK, next.ToJsonString());
        next["refresh_token"].Str().Should().NotBe(refresh);

        // The code works once: a replay means it leaked, so everything issued from it stops working (RFC 6749 §4.1.2).
        (await TokenAsync(clientId, secret, ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", verifier)))
            .Body["error"].Str().Should().Be("invalid_grant");
        linked.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", next["access_token"].Str());
        (await linked.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReusingARotatedRefreshToken_EndsTheLink_AndTheAdminSeesItRevoked()
    {
        var (clientId, secret) = await EnabledClientAsync("reuse");
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var code = QueryHelpers.ParseQuery(new Uri(await SignInAsync(clientId, verifier, state: null)).Query)["code"].ToString();
        var (_, tokens) = await TokenAsync(clientId, secret,
            ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", verifier));
        var refresh = tokens["refresh_token"].Str();

        // With no grace for a retry, so that a second use is at once what it is after the grace period: a stolen token.
        await using var strict = factory.WithWebHostBuilder(b => b.UseSetting("Ucp:RefreshRetryGrace", "00:00:00"));
        using var platform = strict.CreateClient();
        var (_, next) = await TokenAsync(platform, clientId, secret, ("grant_type", "refresh_token"), ("refresh_token", refresh));
        var (reused, reuseBody) = await TokenAsync(platform, clientId, secret, ("grant_type", "refresh_token"), ("refresh_token", refresh));
        reused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        reuseBody["error"].Str().Should().Be("invalid_grant");

        using var agent = factory.CreateAgentClient();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", next["access_token"].Str());
        (await agent.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var admin = await factory.CreateAdminClientAsync();
        var links = (await admin.GetFromJsonAsync<JsonArray>("/admin/identity-linking/links?includeRevoked=true"))!;
        var link = links.First(l => l!["clientId"].Str().Replace("-", string.Empty, StringComparison.Ordinal) == clientId)!;
        link["maskedPhone"].Str().Should().NotContain("123").And.EndWith("56");
        link["revokedAt"].Should().NotBeNull();
    }

    [Fact]
    public async Task ARefreshSentAgainRightAway_IsARetry_AndGetsTheSameTokens()
    {
        // Security review L2: a platform that lost the answer retries; that must not end the shopper's link.
        var (clientId, secret) = await EnabledClientAsync("retry");
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var code = QueryHelpers.ParseQuery(new Uri(await SignInAsync(clientId, verifier, state: null)).Query)["code"].ToString();
        var (_, tokens) = await TokenAsync(clientId, secret,
            ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", verifier));
        var refresh = tokens["refresh_token"].Str();

        var (first, firstBody) = await TokenAsync(clientId, secret, ("grant_type", "refresh_token"), ("refresh_token", refresh));
        var (retry, retryBody) = await TokenAsync(clientId, secret, ("grant_type", "refresh_token"), ("refresh_token", refresh));

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        retry.StatusCode.Should().Be(HttpStatusCode.OK, retryBody.ToJsonString());
        retryBody["access_token"].Str().Should().Be(firstBody["access_token"].Str());
        retryBody["refresh_token"].Str().Should().Be(firstBody["refresh_token"].Str(), "a retry issues nothing new");
        retryBody["scope"].Str().Should().Be(firstBody["scope"].Str());

        // The link lives on, and the rotation goes on from the one new refresh token.
        using var agent = factory.CreateAgentClient();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", retryBody["access_token"].Str());
        (await agent.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await TokenAsync(clientId, secret, ("grant_type", "refresh_token"), ("refresh_token", firstBody["refresh_token"].Str())))
            .Response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ASpentCode_EndsTheLinkOnlyWhenSentByWhoeverKnowsTheVerifier()
    {
        var (clientId, secret) = await EnabledClientAsync("code-replay");
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var code = QueryHelpers.ParseQuery(new Uri(await SignInAsync(clientId, verifier, state: null)).Query)["code"].ToString();
        var (_, tokens) = await TokenAsync(clientId, secret,
            ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", verifier));
        using var agent = factory.CreateAgentClient();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens["access_token"].Str());

        // Someone who saw the spent code but not the verifier: refused, and the shopper's link is untouched.
        var (guess, _) = await TokenAsync(clientId, secret,
            ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", Base64Url(RandomNumberGenerator.GetBytes(32))));
        guess.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await agent.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode.Should().Be(HttpStatusCode.Created);

        // The same code with its verifier a second time: the code leaked, so what it was exchanged for is withdrawn.
        var (replay, replayBody) = await TokenAsync(clientId, secret,
            ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", verifier));
        replay.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        replayBody["error_description"].Str().Should().Contain("already used");
        (await agent.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task LinkingAgain_ReplacesTheTokensOfTheEarlierLinking()
    {
        var (clientId, secret) = await EnabledClientAsync("relink");
        var tokens = new List<JsonObject>();
        for (var i = 0; i < 2; i++)
        {
            var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
            var code = QueryHelpers.ParseQuery(new Uri(await SignInAsync(clientId, verifier, state: null, firstLink: i == 0)).Query)["code"].ToString();
            var (issued, body) = await TokenAsync(clientId, secret,
                ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", verifier));
            issued.StatusCode.Should().Be(HttpStatusCode.OK, body.ToJsonString());
            tokens.Add(body);
        }

        using var old = factory.CreateAgentClient();
        old.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens[0]["access_token"].Str());
        (await old.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var current = factory.CreateAgentClient();
        current.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens[1]["access_token"].Str());
        (await current.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task RevokingTheRefreshToken_StopsItsAccessTokens()
    {
        var (clientId, secret) = await EnabledClientAsync("revoke");
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var code = QueryHelpers.ParseQuery(new Uri(await SignInAsync(clientId, verifier, state: null)).Query)["code"].ToString();
        var (_, tokens) = await TokenAsync(clientId, secret,
            ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", verifier));

        using var browser = factory.CreateBrowser();
        using var revoke = await browser.SendAsync(Form("/oauth/revoke", clientId, secret, ("token", tokens["refresh_token"].Str())));
        revoke.StatusCode.Should().Be(HttpStatusCode.OK);

        using var agent = factory.CreateAgentClient();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens["access_token"].Str());
        (await agent.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ASignInStartedInOneBrowser_IsNotFoundInAnother()
    {
        var (clientId, _) = await EnabledClientAsync("binding");
        using var browser = factory.CreateBrowser();
        using var start = await browser.GetAsync(AuthorizeUrl(clientId, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes("x".PadRight(43, 'x')))), null));
        start.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var page = start.Headers.Location!.ToString();

        using var other = factory.CreateBrowser();
        using var lost = await other.GetAsync(page);
        lost.StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var forged = await other.PostAsync(page + "/phone", new FormUrlEncodedContent([new("phone", "+995555123456")]));
        forged.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AnUnknownRedirectUri_IsNeverRedirectedTo()
    {
        var (clientId, _) = await EnabledClientAsync("redirect");
        using var browser = factory.CreateBrowser();
        var url = AuthorizeUrl(clientId, Base64Url(RandomNumberGenerator.GetBytes(32)), null).Replace(
            Uri.EscapeDataString(Callback), Uri.EscapeDataString("https://evil.test/cb"), StringComparison.Ordinal);
        using var response = await browser.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Headers.Location.Should().BeNull();
        (await response.Content.ReadAsStringAsync()).Should().Contain("not valid");
    }

    [Fact]
    public async Task AWrongCode_IsShownOnThePage_AndTheHostedPagesSpeakGeorgian()
    {
        var (clientId, _) = await EnabledClientAsync("wrong-code");
        using var browser = factory.CreateBrowser();
        using var start = await browser.GetAsync(AuthorizeUrl(clientId, Base64Url(RandomNumberGenerator.GetBytes(32)), null) + "&ui_locales=ka");
        var page = start.Headers.Location!.ToString();
        var html = await browser.GetStringAsync(page);
        html.Should().Contain("lang=\"ka\"").And.Contain("შესვლა ტელეფონით");

        using var sent = await browser.PostAsync(page + "/phone", new FormUrlEncodedContent([new("phone", "555 12 34 56")]));
        sent.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        var otp = OtpPattern().Match(factory.Texts.Last.Text).Value;
        var wrong = otp == "000000" ? "111111" : "000000";

        using var refused = await browser.PostAsync(page + "/code", new FormUrlEncodedContent([new("code", wrong)]));
        refused.StatusCode.Should().Be(HttpStatusCode.OK);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("კოდი არასწორია").And.Contain("aria-invalid=\"true\"");
    }

    [Fact]
    public async Task AFirstLink_NeedsTheCodeEmailedToTheAccount_AndTheOwnerIsToldOfTheLink()
    {
        // Security review H2: the store never verified the phone on the account, so the phone alone links nothing.
        var (clientId, secret) = await EnabledClientAsync("email-confirmation");
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        using var browser = factory.CreateBrowser();
        using var start = await browser.GetAsync(AuthorizeUrl(clientId, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), null));
        var page = start.Headers.Location!.ToString();
        (await browser.PostAsync(page + "/phone", new FormUrlEncodedContent([new("phone", "+995555123456")]))).Dispose();
        var sms = OtpPattern().Match(factory.Texts.Last.Text).Value;
        (await browser.PostAsync(page + "/code", new FormUrlEncodedContent([new("code", sms)]))).Dispose();
        var emailed = OtpPattern().Match(factory.Emails.Last.Text).Value;

        // Consent cannot be given before the email is confirmed, and the texted code is not the emailed one.
        using (var early = await browser.PostAsync(page + "/consent", new FormUrlEncodedContent([new("decision", "allow")])))
        {
            early.StatusCode.Should().Be(HttpStatusCode.OK);
            (await early.Content.ReadAsStringAsync()).Should().Contain("Check your email");
        }

        var wrong = emailed == "000000" ? "111111" : "000000";
        using (var refused = await browser.PostAsync(page + "/email-code", new FormUrlEncodedContent([new("code", wrong)])))
        {
            refused.StatusCode.Should().Be(HttpStatusCode.OK);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("That code is not right").And.Contain("Check your email");
        }

        // A new code waits for the cooldown.
        using (var soon = await browser.PostAsync(page + "/email-resend", new FormUrlEncodedContent([])))
        {
            (await soon.Content.ReadAsStringAsync()).Should().Contain("Wait a moment");
        }

        using var confirmed = await browser.PostAsync(page + "/email-code", new FormUrlEncodedContent([new("code", emailed)]));
        confirmed.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        using var decided = await browser.PostAsync(page + "/consent", new FormUrlEncodedContent([new("decision", "allow")]));
        decided.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        var code = QueryHelpers.ParseQuery(new Uri(decided.Headers.Location!.ToString()).Query)["code"].ToString();

        var before = factory.Emails.Sent.Count;
        var (issued, _) = await TokenAsync(clientId, secret,
            ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", Callback), ("code_verifier", verifier));
        issued.StatusCode.Should().Be(HttpStatusCode.OK);

        // The account's owner hears of the new link.
        factory.Emails.Sent.Count.Should().Be(before + 1);
        var notice = factory.Emails.Last;
        notice.To.Should().Be("nino@example.ge");
        notice.Subject.Should().Contain("was linked to your account");
        notice.Text.Should().Contain("Test assistant email-confirmation");

        // Linking again with the same agent: the customer already confirmed it, so the phone is enough and no email is sent.
        using var again = factory.CreateBrowser();
        using var restart = await again.GetAsync(AuthorizeUrl(clientId, Base64Url(RandomNumberGenerator.GetBytes(32)), null));
        var second = restart.Headers.Location!.ToString();
        (await again.PostAsync(second + "/phone", new FormUrlEncodedContent([new("phone", "+995555123456")]))).Dispose();
        (await again.PostAsync(second + "/code", new FormUrlEncodedContent([new("code", OtpPattern().Match(factory.Texts.Last.Text).Value)]))).Dispose();
        (await again.GetStringAsync(second)).Should().Contain("Allow").And.NotContain("Check your email");
        factory.Emails.Sent.Count.Should().Be(before + 1);
    }

    [Fact]
    public async Task AnAccountWithoutAnEmail_CannotBeLinked()
    {
        // The mock shop's customer 503 has no email address.
        const string phone = "+995555000333";
        var (clientId, _) = await EnabledClientAsync("no-email");
        using var browser = factory.CreateBrowser();
        var (page, otp) = await CodeSentAsync(browser, clientId, phone);
        var before = factory.Emails.Sent.Count;

        using var verified = await browser.PostAsync(page + "/code", new FormUrlEncodedContent([new("code", otp)]));

        verified.StatusCode.Should().Be(HttpStatusCode.OK);
        (await verified.Content.ReadAsStringAsync()).Should().Contain("has no email address").And.Contain("name=\"phone\"");
        factory.Emails.Sent.Count.Should().Be(before);
    }

    [Fact]
    public async Task AConfirmationEmailThatDoesNotLeave_CanBeAskedForAgainAtOnce()
    {
        const string phone = "+995555000444";
        var (clientId, _) = await EnabledClientAsync("email-down");
        using var browser = factory.CreateBrowser();
        var (page, otp) = await CodeSentAsync(browser, clientId, phone);

        factory.Emails.FailNext = true;
        using (var verified = await browser.PostAsync(page + "/code", new FormUrlEncodedContent([new("code", otp)])))
        {
            verified.StatusCode.Should().Be(HttpStatusCode.OK);
            (await verified.Content.ReadAsStringAsync()).Should().Contain("We could not send the email").And.Contain("Check your email");
        }

        using var resent = await browser.PostAsync(page + "/email-resend", new FormUrlEncodedContent([]));
        resent.StatusCode.Should().Be(HttpStatusCode.SeeOther, await resent.Content.ReadAsStringAsync());
        factory.Emails.Last.To.Should().Be("ana@example.ge");
        using var confirmed = await browser.PostAsync(
            page + "/email-code", new FormUrlEncodedContent([new("code", OtpPattern().Match(factory.Emails.Last.Text).Value)]));
        confirmed.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        (await browser.GetStringAsync(page)).Should().Contain("Allow");
    }

    [Fact]
    public async Task ACode_IsTextedOnlyToAllowedCountries_AndNamesTheAgent()
    {
        // Security review M5: texts abroad are what SMS pumping aims at; Georgia only unless the admin adds a country.
        var (clientId, _) = await EnabledClientAsync("countries");
        using var browser = factory.CreateBrowser();
        using var start = await browser.GetAsync(AuthorizeUrl(clientId, Base64Url(RandomNumberGenerator.GetBytes(32)), null));
        var page = start.Headers.Location!.ToString();
        var before = factory.Texts.Sent.Count;

        using var abroad = await browser.PostAsync(page + "/phone", new FormUrlEncodedContent([new("phone", "+44 7700 900123")]));

        abroad.StatusCode.Should().Be(HttpStatusCode.OK);
        (await abroad.Content.ReadAsStringAsync()).Should().Contain("text codes to numbers of that country");
        factory.Texts.Sent.Count.Should().Be(before);

        using var home = await browser.PostAsync(page + "/phone", new FormUrlEncodedContent([new("phone", "+995555000555")]));
        home.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        factory.Texts.Sent.Last(t => t.To == "+995555000555").Text.Should().Contain("to link Test assistant countries to your account");
    }

    [Fact]
    public async Task SignInTexts_StopAtTheHourlyLimit_AndTheOverviewSaysSo()
    {
        var (clientId, _) = await EnabledClientAsync("sms-budget");
        using var admin = await factory.CreateAdminClientAsync();
        (await admin.PutJsonAsync("/admin/identity-linking", Settings(await RevisionAsync(admin), enabled: true, maxSmsPerHour: 10))).Response.EnsureSuccessStatusCode();
        try
        {
            // Other tests texted codes within the hour too: send until the limit says stop, which is after at most ten.
            string? refusal = null;
            for (var i = 0; i < 11 && refusal is null; i++)
            {
                using var browser = factory.CreateBrowser();
                using var start = await browser.GetAsync(AuthorizeUrl(clientId, Base64Url(RandomNumberGenerator.GetBytes(32)), null));
                using var sent = await browser.PostAsync(
                    start.Headers.Location + "/phone", new FormUrlEncodedContent([new("phone", $"+9955550010{i:00}")]));
                refusal = sent.StatusCode == HttpStatusCode.OK ? await sent.Content.ReadAsStringAsync() : null;
            }

            refusal.Should().NotBeNull("the eleventh text in an hour is never sent");
            refusal.Should().Contain("Too many codes were texted in the last hour");
            var alerts = (await admin.GetFromJsonAsync<JsonObject>("/admin/monitoring/alerts"))!["alerts"]!.AsArray();
            var alert = alerts.Single(a => a!["code"].Str() == "sms_budget")!;
            alert["severity"].Str().Should().Be("critical");
            alert["threshold"]!.GetValue<double>().Should().Be(10);
        }
        finally
        {
            (await admin.PutJsonAsync("/admin/identity-linking", Settings(await RevisionAsync(admin), enabled: true, maxSmsPerHour: 10000))).Response.EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task OneAddress_MayAskForOnlySoManyCodesAnHour()
    {
        var (clientId, _) = await EnabledClientAsync("code-send-limit");
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:Auth:CodeSendPermitLimit", "2"));
        using var browser = limited.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        using var start = await browser.GetAsync(AuthorizeUrl(clientId, Base64Url(RandomNumberGenerator.GetBytes(32)), null));
        var page = start.Headers.Location!.ToString();

        for (var i = 0; i < 2; i++)
        {
            using var asked = await browser.PostAsync(page + "/phone", new FormUrlEncodedContent([new("phone", "not a phone")]));
            asked.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var third = await browser.PostAsync(page + "/phone", new FormUrlEncodedContent([new("phone", "+995555000666")]));
        third.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await browser.GetAsync(page)).StatusCode.Should().Be(HttpStatusCode.OK, "only asking for codes is limited by the hour");
    }

    [Fact]
    public async Task WrongCodesSentAtOnce_GetNoMoreAnswersThanTheAttemptLimit()
    {
        // Security review H1: parallel guesses all read the same failure count, and only one of them was counted.
        const string phone = "+995555000111";
        var (clientId, _) = await EnabledClientAsync("parallel-guesses");
        using var browser = factory.CreateBrowser();
        var (page, otp) = await CodeSentAsync(browser, clientId, phone);
        var wrong = Enumerable.Range(0, 40).Select(i => (100000 + i).ToString(CultureInfo.InvariantCulture)).Where(c => c != otp).ToList();

        var answers = await Task.WhenAll(wrong.Take(30).Select(c => GuessAsync(browser, page, c)));

        // Each answer about a code cost one counted attempt; a guess that lost the race learned nothing.
        var answered = answers.Count(IsAnswerAboutTheCode);
        answered.Should().BeInRange(1, 5);
        foreach (var code in wrong.Skip(30))
        {
            if (answered == 5)
            {
                break;
            }

            IsAnswerAboutTheCode(await GuessAsync(browser, page, code)).Should().BeTrue();
            answered++;
        }

        // The fifth counted guess ended the sign-in: the right code is worth nothing now.
        using var late = await browser.PostAsync(page + "/code", new FormUrlEncodedContent([new("code", otp)]));
        late.StatusCode.Should().NotBe(HttpStatusCode.SeeOther);
        (await browser.GetStringAsync(page)).Should().Contain("This sign-in has ended");
    }

    [Fact]
    public async Task WrongCodesForOnePhone_AreCountedAcrossItsSignIns()
    {
        const string phone = "+995555000222";
        var (clientId, _) = await EnabledClientAsync("guesses-per-phone");
        using var first = factory.CreateBrowser();
        using var second = factory.CreateBrowser();
        var (firstPage, firstOtp) = await CodeSentAsync(first, clientId, phone);
        var (secondPage, secondOtp) = await CodeSentAsync(second, clientId, phone);
        var wrong = Enumerable.Range(0, 8).Select(i => (200000 + i).ToString(CultureInfo.InvariantCulture))
            .Where(c => c != firstOtp && c != secondOtp).ToList();

        for (var i = 0; i < 3; i++)
        {
            (await GuessAsync(first, firstPage, wrong[i])).Should().Contain("That code is not right");
        }

        for (var i = 3; i < 5; i++)
        {
            (await GuessAsync(second, secondPage, wrong[i])).Should().Contain("That code is not right");
        }

        // Five wrong codes for this phone within the hour: neither sign-in may guess on, not even rightly.
        (await GuessAsync(second, secondPage, secondOtp)).Should().Contain("Too many wrong codes for this number");
        (await GuessAsync(first, firstPage, firstOtp)).Should().Contain("Too many wrong codes for this number");
    }

    private static bool IsAnswerAboutTheCode(string html) =>
        html.Contains("That code is not right", StringComparison.Ordinal) || html.Contains("Too many wrong codes. Go back", StringComparison.Ordinal);

    private static async Task<string> GuessAsync(HttpClient browser, string page, string code)
    {
        using var response = await browser.PostAsync(page + "/code", new FormUrlEncodedContent([new("code", code)]));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>Starts a sign-in and has a code texted to <paramref name="phone"/>.</summary>
    private async Task<(string Page, string Otp)> CodeSentAsync(HttpClient browser, string clientId, string phone)
    {
        using var start = await browser.GetAsync(AuthorizeUrl(clientId, Base64Url(RandomNumberGenerator.GetBytes(32)), null));
        var page = start.Headers.Location!.ToString();
        using var sent = await browser.PostAsync(page + "/phone", new FormUrlEncodedContent([new("phone", phone)]));
        sent.StatusCode.Should().Be(HttpStatusCode.SeeOther, await sent.Content.ReadAsStringAsync());
        return (page, OtpPattern().Match(factory.Texts.Sent.Last(t => t.To == phone).Text).Value);
    }

    /// <param name="firstLink">Whether the customer has no link with this agent yet, so the emailed code is asked for.</param>
    private async Task<string> SignInAsync(string clientId, string verifier, string? state, bool firstLink = true)
    {
        using var browser = factory.CreateBrowser();
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var start = await browser.GetAsync(AuthorizeUrl(clientId, challenge, state));
        start.StatusCode.Should().Be(HttpStatusCode.Redirect, await start.Content.ReadAsStringAsync());
        var page = start.Headers.Location!.ToString();
        page.Should().StartWith("/oauth/login/");

        using var phoneStep = await browser.GetAsync(page);
        phoneStep.Headers.TryGetValues("Content-Security-Policy", out var csp).Should().BeTrue();
        csp!.Single().Should().Contain("form-action 'self'");
        (await phoneStep.Content.ReadAsStringAsync()).Should().Contain("Sign in with your phone");

        using var sent = await browser.PostAsync(page + "/phone", new FormUrlEncodedContent([new("phone", "+995 555 12 34 56")]));
        sent.StatusCode.Should().Be(HttpStatusCode.SeeOther, await sent.Content.ReadAsStringAsync());
        var text = factory.Texts.Last;
        text.To.Should().Be("+995555123456");
        text.Sender.Should().Be("TestShop");
        var otp = OtpPattern().Match(text.Text).Value;

        using var verified = await browser.PostAsync(page + "/code", new FormUrlEncodedContent([new("code", otp)]));
        verified.StatusCode.Should().Be(HttpStatusCode.SeeOther, await verified.Content.ReadAsStringAsync());

        if (firstLink)
        {
            // A first link with this agent: the code emailed to the store account's address comes before consent.
            (await browser.GetStringAsync(page)).Should().Contain("Check your email").And.Contain("n•••@example.ge").And.NotContain("nino@example.ge");
            var mail = factory.Emails.Last;
            mail.To.Should().Be("nino@example.ge");
            mail.From.Should().Be("no-reply@shop.test");
            mail.Text.Should().Contain("Test assistant");
            using var confirmed = await browser.PostAsync(page + "/email-code", new FormUrlEncodedContent([new("code", OtpPattern().Match(mail.Text).Value)]));
            confirmed.StatusCode.Should().Be(HttpStatusCode.SeeOther, await confirmed.Content.ReadAsStringAsync());
        }

        var consent = await browser.GetStringAsync(page);
        consent.Should().Contain("Allow").And.Contain("Test assistant");

        using var decided = await browser.PostAsync(page + "/consent", new FormUrlEncodedContent([new("decision", "allow")]));
        decided.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        return decided.Headers.Location!.ToString();
    }

    private async Task<(string ClientId, string Secret)> EnabledClientAsync(string name)
    {
        using var admin = await factory.CreateAdminClientAsync();
        var current = (await admin.GetFromJsonAsync<JsonObject>("/admin/identity-linking"))!;
        if (!current["status"]!["active"]!.GetValue<bool>())
        {
            (await admin.PutJsonAsync("/admin/identity-linking", Settings(current["revision"]!.GetValue<int>(), enabled: true))).Response.EnsureSuccessStatusCode();
        }

        using var agent = factory.CreateAgentClient();

        // The agent is enrolled by its first call. On a busy machine the very first profile fetch of a fresh host can
        // time out, so the call is repeated until one is answered.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if ((await agent.PostJsonAsync(Checkouts, CheckoutTests.Body())).Response.StatusCode == HttpStatusCode.Created)
            {
                break;
            }
        }

        var (_, credentials) = await admin.PostJsonAsync("/admin/identity-linking/clients", new
        {
            agentId = await AgentIdAsync(admin, AgentProfiles.Full), name = "Test assistant " + name, redirectUris = new[] { Callback }, confidential = true,
        });
        return (credentials["client"]!["id"].Str().Replace("-", string.Empty, StringComparison.Ordinal), credentials["secret"].Str());
    }

    /// <summary>Every test signs in with the one seeded phone, so the hourly limit is set to its highest.</summary>
    private static object Settings(int revision, bool enabled, int? maxSmsPerHour = null) => new
    {
        maxSmsPerHour,
        revision,
        enabled,
        smsSender = "TestShop",
        emailSender = "no-reply@shop.test",
        otp = new { codeLength = 6, codeLifetimeSeconds = 300, maxCodeAttempts = 5, resendCooldownSeconds = 60, maxCodesPerPhonePerHour = 20 },
        tokens = new { accessTokenLifetimeMinutes = 60, refreshTokenLifetimeDays = 90 },
        notifySavedCardCharges = true,
    };

    private static async Task<int> RevisionAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<JsonObject>("/admin/identity-linking"))!["revision"]!.GetValue<int>();

    private async Task<string> AgentIdAsync(HttpClient admin, string profile)
    {
        var agents = (await admin.GetFromJsonAsync<JsonArray>("/admin/agents"))!;
        return agents.Single(a => a!["profileUrl"].Str() == factory.Agents.UrlOf(profile))!["id"].Str();
    }

    private static string AuthorizeUrl(string clientId, string challenge, string? state) =>
        $"/oauth/authorize?response_type=code&client_id={clientId}&redirect_uri={Uri.EscapeDataString(Callback)}&scope={Uri.EscapeDataString(Scope)}" +
        $"&code_challenge={challenge}&code_challenge_method=S256{(state is null ? string.Empty : "&state=" + state)}";

    private async Task<(HttpResponseMessage Response, JsonObject Body)> TokenAsync(string clientId, string secret, params (string Key, string Value)[] fields)
    {
        using var client = factory.CreateClient();
        return await TokenAsync(client, clientId, secret, fields);
    }

    private static async Task<(HttpResponseMessage Response, JsonObject Body)> TokenAsync(
        HttpClient client, string clientId, string secret, params (string Key, string Value)[] fields)
    {
        var response = await client.SendAsync(Form("/oauth/token", clientId, secret, fields));
        var text = await response.Content.ReadAsStringAsync();
        return (response, JsonNode.Parse(text)!.AsObject());
    }

    private static HttpRequestMessage Form(string path, string clientId, string secret, params (string Key, string Value)[] fields)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Uri.EscapeDataString(clientId)}:{Uri.EscapeDataString(secret)}")));
        return request;
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [GeneratedRegex(@"\b\d{6}\b")]
    private static partial Regex OtpPattern();
}
