using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;

namespace UcpIntegrator.Api.EndToEndTests.Auth;

/// <summary>Security review M7: an admin can add an authenticator app, and then a password alone no longer signs in.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class TwoFactorTests(ApiFactory factory)
{
    private const string Email = "twostep@local.dev";

    [Fact]
    public async Task TwoStepSignIn_OnceOn_NeedsTheAuthenticatorCode_OrARecoveryCodeOnce()
    {
        using var client = factory.CreateSessionClient();
        var session = await client.LoginOrFailAsync(Email);
        session.Profile.TwoFactorEnabled.Should().BeFalse();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        // Another browser is signed in at the same time: turning two-step on must end that session.
        using var elsewhere = factory.CreateSessionClient();
        await elsewhere.LoginOrFailAsync(Email);

        using var early = await client.PostAsJsonAsync("/admin/auth/two-factor/enable", new { code = "123456" });
        early.StatusCode.Should().Be(HttpStatusCode.Conflict, "there is no key yet");

        var setup = (await (await client.PostEmptyAsync("/admin/auth/two-factor/setup")).Content.ReadFromJsonAsync<JsonObject>())!;
        var key = setup["key"]!.GetValue<string>();
        setup["uri"]!.GetValue<string>().Should().StartWith("otpauth://totp/").And.Contain($"secret={key}");

        // Set up but not turned on: the password alone still signs in.
        using (var plain = factory.CreateSessionClient())
        {
            (await plain.LoginAsync(Email, AuthClientExtensions.DevPassword)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var wrong = await client.PostAsJsonAsync("/admin/auth/two-factor/enable", new { code = "000000" });
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var enabled = await client.PostAsJsonAsync("/admin/auth/two-factor/enable", new { code = Totp(key) });
        enabled.StatusCode.Should().Be(HttpStatusCode.OK, await enabled.Content.ReadAsStringAsync());
        var body = (await enabled.Content.ReadFromJsonAsync<JsonObject>())!;
        var recovery = body["recoveryCodes"]!.AsArray().Select(c => c!.GetValue<string>()).ToList();
        recovery.Should().HaveCount(10).And.OnlyHaveUniqueItems();
        body["session"]!["profile"]!["twoFactorEnabled"]!.GetValue<bool>().Should().BeTrue();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body["session"]!["accessToken"]!.GetValue<string>());

        try
        {
            (await elsewhere.PostEmptyAsync("/admin/auth/refresh")).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the other session was ended");

            using var fresh = factory.CreateSessionClient();
            using var passwordOnly = await fresh.LoginAsync(Email, AuthClientExtensions.DevPassword);
            passwordOnly.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await passwordOnly.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>().Should().Be("Auth.SecondFactorRequired");
            (await fresh.PostEmptyAsync("/admin/auth/refresh")).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "no session starts on the password alone");

            (await LoginAsync(fresh, "000000")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await LoginAsync(fresh, "not-a-recovery-code")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            // A wrong password never reaches the second step, so it cannot be told from an account without one.
            using var badPassword = await fresh.PostAsJsonAsync("/admin/auth/login", new { email = Email, password = "Wrong-Password-123", code = Totp(key) });
            (await badPassword.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>().Should().Be("Auth.InvalidCredentials");

            (await LoginAsync(fresh, Totp(key))).StatusCode.Should().Be(HttpStatusCode.OK);
            (await LoginAsync(fresh, recovery[0])).StatusCode.Should().Be(HttpStatusCode.OK);
            (await LoginAsync(fresh, recovery[0])).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "a recovery code works once");

            (await client.PostEmptyAsync("/admin/auth/two-factor/setup")).StatusCode.Should().Be(HttpStatusCode.Conflict, "it is already on");
            using var noPassword = await client.PostAsJsonAsync("/admin/auth/two-factor/disable", new { password = "Wrong-Password-123" });
            noPassword.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        finally
        {
            // The account is shared by the test group: leave it as it was found.
            using var disabled = await client.PostAsJsonAsync("/admin/auth/two-factor/disable", new { password = AuthClientExtensions.DevPassword });
            disabled.StatusCode.Should().Be(HttpStatusCode.OK, await disabled.Content.ReadAsStringAsync());
        }

        using var after = factory.CreateSessionClient();
        (await after.LoginAsync(Email, AuthClientExtensions.DevPassword)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await LoginAsync(after, recovery[1])).StatusCode.Should().Be(HttpStatusCode.OK, "with two-step off the code is not looked at");
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string code) =>
        client.PostAsJsonAsync("/admin/auth/login", new { email = Email, password = AuthClientExtensions.DevPassword, code });

    /// <summary>RFC 6238 with the defaults every authenticator app uses: HMAC-SHA1, 30 seconds, six digits.</summary>
    private static string Totp(string base32Key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(base32Key.TrimEnd('=').ToUpperInvariant().Select(c => Convert.ToString(alphabet.IndexOf(c, StringComparison.Ordinal), 2).PadLeft(5, '0')));
        var key = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var counter = BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(counter);
        }

#pragma warning disable CA5350 // TOTP is defined over HMAC-SHA1.
        var hash = HMACSHA1.HashData(key, counter);
#pragma warning restore CA5350
        var offset = hash[^1] & 0x0F;
        var value = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (value % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }
}
