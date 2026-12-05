using System.Text.Json.Nodes;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Mapping;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Paths;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.Engine;

public sealed class ResponseMapperTests
{
    private const string Minor = "{{ value * 100 | math.round }}";

    private readonly ResponseMapper _mapper = new(new JsonPathQuery(), new ScribanSandbox());

    [Fact]
    public void Map_BuildsNestedObjectsAndListsWithTemplates()
    {
        var body = JsonNode.Parse("""
            { "currency": "GEL", "data": [ { "id": 101, "name": "Saperavi", "price": 34.5 }, { "id": 102, "name": "Kindzmarauli", "price": 29 } ] }
            """);
        var mapping = new FieldMapping
        {
            Fields = new Dictionary<string, FieldMapping>
            {
                ["items"] = new()
                {
                    Path = "$.data[*]",
                    Items = new()
                    {
                        Fields = new Dictionary<string, FieldMapping>
                        {
                            ["id"] = new() { Path = "$.id" },
                            ["title"] = new() { Path = "$.name", Template = "{{ value | string.upcase }}" },
                            ["price"] = new()
                            {
                                Fields = new Dictionary<string, FieldMapping>
                                {
                                    ["amountMinor"] = new() { Path = "$.price", Template = Minor },
                                    ["currency"] = new() { Template = "{{ root.currency }}" },
                                },
                            },
                        },
                    },
                },
            },
        };

        var result = Map(mapping, body);

        result.Value!.ToJsonString().Should().Be(
            """{"items":[{"id":101,"title":"SAPERAVI","price":{"amountMinor":3450,"currency":"GEL"}},{"id":102,"title":"KINDZMARAULI","price":{"amountMinor":2900,"currency":"GEL"}}]}""");
    }

    [Fact]
    public void Map_LeavesOutFieldsThatMapToNothing()
    {
        var body = JsonNode.Parse("""{ "token": "c_1", "customer": null }""");
        var mapping = new FieldMapping
        {
            Fields = new Dictionary<string, FieldMapping>
            {
                ["ref"] = new() { Path = "$.token" },
                ["buyer"] = new() { Path = "$.customer", Fields = new Dictionary<string, FieldMapping> { ["fullName"] = new() { Path = "$.name" } } },
                ["note"] = new() { Path = "$.missing" },
            },
        };

        Map(mapping, body).Value!.ToJsonString().Should().Be("""{"ref":"c_1"}""");
    }

    [Fact]
    public void Map_RejectsAMappingThatIsBothObjectAndList()
    {
        var mapping = new FieldMapping
        {
            Fields = new Dictionary<string, FieldMapping>
            {
                ["broken"] = new() { Path = "$.x", Items = new(), Fields = new Dictionary<string, FieldMapping>() },
            },
        };

        var result = Map(mapping, JsonNode.Parse("{}"));

        result.Error.Code.Should().Be(ResponseMapper.ErrorCode);
        result.Error.Message.Should().StartWith("At /r/fields/broken:");
    }

    [Fact]
    public void Map_ReportsTemplateErrorsWithTheirLocation()
    {
        var mapping = new FieldMapping { Fields = new Dictionary<string, FieldMapping> { ["x"] = new() { Template = "{{ if }}" } } };

        Map(mapping, JsonNode.Parse("{}")).Error.Message.Should().StartWith("At /r/fields/x:");
    }

    private Result<JsonNode?> Map(FieldMapping mapping, JsonNode? body) =>
        _mapper.Map(mapping, body, TemplateScope.Empty.With("root", ScriptValues.From(body)), "/r", CancellationToken.None);
}
