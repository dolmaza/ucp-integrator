using System.Text.Json.Nodes;
using Moq;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Connectors.Canonical;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Application.UnitTests.Connectors;

public sealed class TestRunnerTests
{
    private readonly Mock<IOperationExecutor> _executor = new();
    private readonly Mock<ISampleInputRenderer> _renderer = new();
    private readonly List<(string Template, IReadOnlyDictionary<string, JsonNode> Results)> _renders = [];

    public TestRunnerTests()
    {
        // Answers like the platform did when the recording was made.
        _executor.Setup(e => e.ExecuteAsync(It.IsAny<ConnectorDefinition>(), It.IsAny<string>(), It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConnectorDefinition _, string key, JsonObject _, CancellationToken _) =>
                new OperationExecution(ConnectorFixtures.Recorded[key].Output.DeepClone(), null, null, TimeSpan.FromMilliseconds(5)));
        var inputsByTemplate = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var contract in OperationContracts.All)
        {
            inputsByTemplate.TryAdd(contract.DefaultSampleInput, ConnectorFixtures.Recorded[contract.Key].Input);
        }

        _renderer.Setup(r => r.Render(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, JsonNode>>(), It.IsAny<CancellationToken>()))
            .Returns((string template, IReadOnlyDictionary<string, JsonNode> results, CancellationToken _) =>
            {
                _renders.Add((template, new Dictionary<string, JsonNode>(results)));
                return Result.Success((JsonObject)inputsByTemplate[template].DeepClone());
            });
    }

    [Fact]
    public async Task Run_EveryOperation_PassesAndChainsEarlierOutputs()
    {
        var results = await Runner().RunAsync(ConnectorFixtures.MockShop, OperationCatalog.All.Select(o => o.Key), new Dictionary<string, JsonNode>(), CancellationToken.None);

        results.Should().HaveCount(OperationCatalog.All.Count).And.OnlyContain(r => r.Passed);
        _renders[0].Results.Should().BeEmpty();
        _renders[^1].Results.Keys.Should().Contain(["catalog_search", "cart_create", "order_placePending", "customer_findByPhone"]);
    }

    [Fact]
    public async Task Run_OutputThatBreaksTheContract_FailsAtTheContractStage()
    {
        _executor.Setup(e => e.ExecuteAsync(It.IsAny<ConnectorDefinition>(), OperationKeys.CartGet, It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OperationExecution(new JsonObject { ["ref"] = "c_1" }, null, null, TimeSpan.Zero));

        var result = (await Runner().RunAsync(ConnectorFixtures.MockShop, [OperationKeys.CartGet], Earlier(), CancellationToken.None)).Single();

        result.Passed.Should().BeFalse();
        result.Failure!.Stage.Should().Be(FailureStage.Contract);
        result.Output.Should().NotBeNull("the editor shows what the mapping produced");
    }

    [Fact]
    public async Task Run_SampleInputThatBreaksTheContract_FailsBeforeCallingThePlatform()
    {
        var definition = ConnectorFixtures.MockShop with { SampleInputs = new Dictionary<string, string> { [OperationKeys.CartGet] = "{}" } };
        _renderer.Setup(r => r.Render("{}", It.IsAny<IReadOnlyDictionary<string, JsonNode>>(), It.IsAny<CancellationToken>())).Returns(Result.Success(new JsonObject()));

        var result = (await Runner().RunAsync(definition, [OperationKeys.CartGet], Earlier(), CancellationToken.None)).Single();

        result.Failure!.Stage.Should().Be(FailureStage.Input);
        _executor.Verify(e => e.ExecuteAsync(It.IsAny<ConnectorDefinition>(), It.IsAny<string>(), It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Run_PlatformFailure_IsReportedAndLaterOperationsStillRun()
    {
        var failure = new OperationFailure(FailureStage.Platform, "unavailable", "down");
        _executor.Setup(e => e.ExecuteAsync(It.IsAny<ConnectorDefinition>(), OperationKeys.CatalogSearch, It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OperationExecution(null, failure, null, TimeSpan.Zero));

        var results = await Runner().RunAsync(ConnectorFixtures.MockShop, [OperationKeys.CatalogSearch, OperationKeys.CartCreate], new Dictionary<string, JsonNode>(), CancellationToken.None);

        results.Select(r => (r.OperationKey, r.Passed)).Should().Equal((OperationKeys.CatalogSearch, false), (OperationKeys.CartCreate, true));
        results[0].Failure.Should().Be(failure);
    }

    private static Dictionary<string, JsonNode> Earlier() => new()
    {
        ["cart_create"] = ConnectorFixtures.Recorded[OperationKeys.CartCreate].Output.DeepClone(),
    };

    private TestRunner Runner() => new(_executor.Object, _renderer.Object);
}
