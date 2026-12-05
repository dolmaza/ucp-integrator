using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Domain.UnitTests.Connectors;

public sealed class DefinitionRulesTests
{
    [Fact]
    public void CompleteDefinition_HasNoProblems() =>
        TestDefinitions.Complete().FindProblems().Should().BeEmpty();

    [Theory]
    [InlineData("ftp://shop.example")]
    [InlineData("/relative")]
    [InlineData("https://user:pass@shop.example")]
    public void BaseUrl_MustBeAPlainHttpUrl(string url) =>
        (TestDefinitions.Complete() with { BaseUrl = url }).FindProblems()
            .Should().ContainSingle().Which.Location.Should().Be("/baseUrl");

    [Fact]
    public void UndefinedAuthScheme_IsAProblem_SoItCanNeverBeTestedOrPublished() =>
        (TestDefinitions.Complete() with { Auth = new ConnectorAuth { Scheme = (AuthScheme)99, SecretRef = "key" } })
            .FindProblems().Should().ContainSingle().Which.Location.Should().Be("/auth/scheme");

    [Fact]
    public void UnknownOperation_IsReportedAtItsKey()
    {
        var definition = TestDefinitions.Complete() with
        {
            Operations = new Dictionary<string, OperationDefinition> { ["cart.teleport"] = TestDefinitions.Operation() },
        };

        definition.FindProblems().Should().ContainSingle().Which.Location.Should().Be("/operations/cart.teleport");
    }

    [Fact]
    public void ProblemsInNestedMappings_PointAtTheField()
    {
        var operation = TestDefinitions.Operation() with
        {
            Response = new FieldMapping
            {
                Fields = new Dictionary<string, FieldMapping>
                {
                    ["lines"] = new() { Items = new FieldMapping { Fields = new Dictionary<string, FieldMapping> { ["qty"] = new() } } },
                },
            },
        };
        var definition = TestDefinitions.Complete() with
        {
            Operations = new Dictionary<string, OperationDefinition> { ["cart.get"] = operation },
        };

        definition.FindProblems().Select(p => p.Location).Should().BeEquivalentTo(
            "/operations/cart.get/response/fields/lines/path",
            "/operations/cart.get/response/fields/lines/items/fields/qty");
    }

    [Fact]
    public void ResponseRoot_MustBeAnObject()
    {
        var definition = TestDefinitions.Complete() with
        {
            Operations = new Dictionary<string, OperationDefinition>
            {
                ["cart.get"] = TestDefinitions.Operation() with { Response = new FieldMapping { Path = "$" } },
            },
        };

        definition.FindProblems().Should().ContainSingle().Which.Location.Should().Be("/operations/cart.get/response");
    }

    [Fact]
    public void GetWithBody_AndBadErrorStatus_AreReported()
    {
        var operation = TestDefinitions.Operation() with
        {
            Body = "{}",
            Errors = [new ErrorRule { Status = "4x4" }, new ErrorRule { Status = "4xx", When = new ErrorCondition { Path = "$.code", Operator = ConditionOperator.EqualTo } }],
        };
        var definition = TestDefinitions.Complete() with
        {
            Operations = new Dictionary<string, OperationDefinition> { ["cart.get"] = operation },
        };

        definition.FindProblems().Select(p => p.Location).Should().BeEquivalentTo(
            "/operations/cart.get/body",
            "/operations/cart.get/errors/0/status",
            "/operations/cart.get/errors/1/when/value");
    }

    [Theory]
    [InlineData(AuthScheme.ApiKey, "/auth/secretRef", "/auth/headerName")]
    [InlineData(AuthScheme.Basic, "/auth/secretRef", "/auth/username")]
    [InlineData(AuthScheme.OAuth2ClientCredentials, "/auth/secretRef", "/auth/clientId", "/auth/tokenUrl")]
    [InlineData(AuthScheme.Hmac, "/auth/secretRef", "/auth/headerName", "/auth/payloadTemplate")]
    public void AuthScheme_RequiresItsSettings(AuthScheme scheme, params string[] expected) =>
        (TestDefinitions.Complete() with { Auth = new ConnectorAuth { Scheme = scheme } }).FindProblems()
            .Select(p => p.Location).Should().BeEquivalentTo(expected);

    [Fact]
    public void Pointer_EscapesSlashesAndTildes() =>
        DefinitionPointer.Of("a/b", "c~d").Should().Be("/a~1b/c~0d");
}
