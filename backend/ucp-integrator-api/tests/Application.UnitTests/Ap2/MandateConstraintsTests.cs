using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ap2;

namespace UcpIntegrator.Application.UnitTests.Ap2;

public sealed class MandateConstraintsTests
{
    private static readonly string[] Hosts = ["shop.test", "agents.shop.test"];

    private static JsonObject Checkout(params (string Id, int Quantity)[] lines) => new()
    {
        ["line_items"] = new JsonArray([.. lines.Select(l => (JsonNode)new JsonObject { ["item"] = new JsonObject { ["id"] = l.Id }, ["quantity"] = l.Quantity })]),
    };

    private static JsonObject Open(params JsonObject[] constraints) => new() { ["constraints"] = new JsonArray([.. constraints]) };

    private static JsonObject Items(params (string[] Acceptable, int Quantity)[] requirements) => new()
    {
        ["type"] = MandateConstraints.LineItems,
        ["items"] = new JsonArray([.. requirements.Select((r, i) => (JsonNode)new JsonObject
        {
            ["id"] = $"req-{i}",
            ["acceptable_items"] = new JsonArray([.. r.Acceptable.Select(a => (JsonNode)new JsonObject { ["id"] = a, ["title"] = a })]),
            ["quantity"] = r.Quantity,
        })]),
    };

    private static JsonObject Merchants(params JsonObject[] allowed) => new()
    {
        ["type"] = MandateConstraints.AllowedMerchants,
        ["allowed"] = new JsonArray([.. allowed]),
    };

    [Fact]
    public void AnOpenMandateThatShowsNoConstraints_AllowsNothing()
    {
        // Left out, or made selectively disclosable and withheld: either way it is not a mandate without limits.
        MandateConstraints.Evaluate([new JsonObject { ["vct"] = "mandate.checkout.open.1" }], Checkout(("101", 1)), Hosts)!
            .Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);
        MandateConstraints.Evaluate([Open()], Checkout(("101", 1)), Hosts).Should().BeNull("an empty list is the user's choice of no limits");
    }

    [Theory]
    [InlineData("https://www.shop.test/", null, true)]
    [InlineData(null, "agents.shop.test", true)]
    [InlineData("https://other.test", "m-1", false)]
    public void AllowedMerchants_MatchThisBusinessByWebsiteOrHost(string? website, string? id, bool allowed)
    {
        var merchant = new JsonObject { ["id"] = id ?? "m-1", ["name"] = "Shop" };
        if (website is not null)
        {
            merchant["website"] = website;
        }

        MandateConstraints.Evaluate([Open(Merchants(merchant))], Checkout(("101", 1)), Hosts).Should().Match<Ap2Failure?>(f => (f == null) == allowed);
    }

    [Fact]
    public void LineItems_EachRequirementMetByItsOwnItems_Holds() =>
        MandateConstraints.Evaluate([Open(Items((["101", "102"], 2), (["105"], 1)))], Checkout(("101", 1), ("102", 1), ("105", 1)), Hosts)
            .Should().BeNull();

    [Fact]
    public void LineItems_AnItemNoRequirementAllows_IsAScopeMismatch() =>
        MandateConstraints.Evaluate([Open(Items((["101"], 1)))], Checkout(("101", 1), ("999", 1)), Hosts)!
            .Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);

    [Fact]
    public void LineItems_TooFewOfARequiredItem_IsAScopeMismatch() =>
        MandateConstraints.Evaluate([Open(Items((["101"], 2)))], Checkout(("101", 1)), Hosts).Should().NotBeNull();

    [Fact]
    public void LineItems_NeedAMatchingNotAGreedyAssignment()
    {
        // Greedy would give 101 to the first requirement and leave the second unmet; a flow finds 102 for the first.
        var constraint = Items((["101", "102"], 1), (["101"], 1));

        MandateConstraints.Evaluate([Open(constraint)], Checkout(("101", 1), ("102", 1)), Hosts).Should().BeNull();
    }

    [Fact]
    public void AnUnknownConstraint_Fails() =>
        MandateConstraints.Evaluate([Open(new JsonObject { ["type"] = "checkout.max_amount" })], Checkout(("101", 1)), Hosts)!
            .Message.Should().Contain("checkout.max_amount");
}
