using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Mapping;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Paths;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.Engine;

public sealed class ErrorRuleMatcherTests
{
    private static readonly ErrorRule[] Rules =
    [
        new() { Status = "409", When = new() { Path = "$.code", Operator = ConditionOperator.EqualTo, Value = "insufficient_stock" }, Code = CanonicalErrorCode.OutOfStock, Message = "{{ root.message }}" },
        new() { Status = "4xx", Code = CanonicalErrorCode.InvalidInput },
        new() { Status = "200", When = new() { Path = "$.data[*]", Operator = ConditionOperator.Missing }, Code = CanonicalErrorCode.NotFound },
    ];

    private readonly ErrorRuleMatcher _matcher = new(new JsonPathQuery(), new ScribanSandbox());

    [Fact]
    public void Match_TakesTheFirstRuleWhoseConditionHolds()
    {
        var failure = Match(409, """{ "code": "insufficient_stock", "message": "Only 2 left." }""");

        failure.Should().Be(new OperationFailure(FailureStage.Platform, "outOfStock", "Only 2 left."));
    }

    [Fact]
    public void Match_FallsThroughWhenAConditionDoesNotHold()
    {
        Match(409, """{ "code": "locked" }""")!.Code.Should().Be("invalidInput");
    }

    [Fact]
    public void Match_CanTreatASuccessfulStatusAsAFailure()
    {
        Match(200, """{ "data": [] }""")!.Code.Should().Be("notFound");
        Match(200, """{ "data": [ { "id": 1 } ] }""").Should().BeNull();
    }

    [Theory]
    [InlineData(404, "notFound")]
    [InlineData(429, "rateLimited")]
    [InlineData(503, "unavailable")]
    public void Match_UnclaimedErrorStatusesGetTheErrorTheyImply(int status, string code)
    {
        var failure = _matcher.Match([], status, null, TemplateScope.Empty, CancellationToken.None).Value;

        failure!.Code.Should().Be(code);
    }

    private OperationFailure? Match(int status, string body) =>
        _matcher.Match(Rules, status, JsonNode.Parse(body), TemplateScope.Empty.With("root", ScriptValues.From(JsonNode.Parse(body))), CancellationToken.None).Value;
}
