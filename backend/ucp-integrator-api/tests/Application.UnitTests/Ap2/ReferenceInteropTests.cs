using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.UnitTests.Ucp.Signatures;

namespace UcpIntegrator.Application.UnitTests.Ap2;

/// <summary>
/// Security review M11: the verifier against checkout mandates made by the AP2 reference SDK (Python), not by this
/// repository's own test signer. The vectors and how to regenerate them are in <c>Ap2/Reference</c>.
/// </summary>
public sealed class ReferenceInteropTests
{
    private static readonly Uri Profile = new("https://agent.test/profile.json");

    /// <summary>The vectors' closing hops are made out to <c>https://shop.example</c>.</summary>
    private static readonly string[] Hosts = ["shop.example"];
    private static readonly JsonObject Vectors = JsonNode.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Ap2", "Reference", "ap2-reference-vectors.json")))!.AsObject();

    public static TheoryData<string> Names() => [.. Vectors["vectors"]!.AsArray().Select(v => v!["name"]!.GetValue<string>())];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task AMandateFromTheReferenceSdk_Verifies_AndReadsAsTheSdkReadsIt(string name)
    {
        var vector = Vectors["vectors"]!.AsArray().Single(v => v!["name"]!.GetValue<string>() == name)!.AsObject();
        var autonomous = vector["autonomous"]!.GetValue<bool>();
        var reference = vector["reference_payloads"]!.AsArray();

        var (verified, failure) = await Verifier().VerifyAsync(vector["token"]!.GetValue<string>(), Profile, Hosts, CancellationToken.None);

        failure.Should().BeNull(failure?.Message);
        verified!.IsAutonomous.Should().Be(autonomous);
        verified.CheckoutJwt.Should().Be(Vectors["checkout_jwt"]!.GetValue<string>());

        // What the verifier read is what the SDK's own verifier read from the same token.
        JsonNode.DeepEquals(verified.Closed, reference[^1]).Should().BeTrue($"closed: {verified.Closed.ToJsonString()} vs {reference[^1]!.ToJsonString()}");
        verified.OpenMandates.Should().HaveCount(reference.Count - 1);
        for (var i = 0; i < verified.OpenMandates.Count; i++)
        {
            JsonNode.DeepEquals(verified.OpenMandates[i], reference[i]).Should()
                .BeTrue($"open: {verified.OpenMandates[i].ToJsonString()} vs {reference[i]!.ToJsonString()}");
        }
    }

    [Fact]
    public async Task AReferenceMandate_IsRefusedOnceTampered_OrUnderAnotherPlatformKey()
    {
        var token = Vectors["vectors"]!.AsArray().Single(v => v!["name"]!.GetValue<string>() == "autonomous_constraints")!["token"]!.GetValue<string>();

        // The last disclosure of the open mandate dropped: the closing hop's sd_hash no longer matches.
        var segments = token.Split("~~");
        var redacted = segments[0][..segments[0].LastIndexOf('~')] + "~~" + segments[1];
        (await Verifier().VerifyAsync(redacted, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);

        using var other = new MandateKey("platform_2026");
        (await Verifier(other.PublicJwk).VerifyAsync(token, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AReferenceMandateMadeOutToAnotherBusiness_IsRefused()
    {
        var token = Vectors["vectors"]!.AsArray().Single(v => v!["name"]!.GetValue<string>() == "autonomous_sd_hash")!["token"]!.GetValue<string>();

        (await Verifier().VerifyAsync(token, Profile, ["other.example"], CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);
    }

    [Fact]
    public async Task TheConstraintsOfAReferenceMandate_AreEvaluated_AndWithheldEntriesAllowNothing()
    {
        string[] hosts = ["m-1"];
        var checkout = JsonNode.Parse("""{"line_items":[{"item":{"id":"SKU-A"},"quantity":2}]}""")!.AsObject();
        var other = JsonNode.Parse("""{"line_items":[{"item":{"id":"SKU-Z"},"quantity":2}]}""")!.AsObject();

        var full = await VerifiedAsync("autonomous_constraints");
        MandateConstraints.Evaluate(full.OpenMandates, checkout, hosts).Should().BeNull();
        MandateConstraints.Evaluate(full.OpenMandates, other, hosts)!.Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);
        MandateConstraints.Evaluate(full.OpenMandates, checkout, ["m-9"])!.Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);

        // The agent withheld which merchants and items the user allowed: nothing is allowed.
        var redacted = await VerifiedAsync("autonomous_redacted");
        MandateConstraints.Evaluate(redacted.OpenMandates, checkout, hosts)!.Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);
    }

    private static async Task<VerifiedCheckoutMandate> VerifiedAsync(string name)
    {
        var token = Vectors["vectors"]!.AsArray().Single(v => v!["name"]!.GetValue<string>() == name)!["token"]!.GetValue<string>();
        var (verified, failure) = await Verifier().VerifyAsync(token, Profile, Hosts, CancellationToken.None);
        failure.Should().BeNull(failure?.Message);
        return verified!;
    }

    private static CheckoutMandateVerifier Verifier(JsonObject? platformKey = null)
    {
        var profiles = new FakeProfiles();
        profiles.Publish(platformKey ?? Vectors["platform_key"]!.DeepClone().AsObject());
        var clock = new FixedClock(DateTimeOffset.FromUnixTimeSeconds(Vectors["generated_at"]!.GetValue<long>()).AddMinutes(1));
        return new CheckoutMandateVerifier(profiles, new EcOnlyVerifier(), clock);
    }
}
