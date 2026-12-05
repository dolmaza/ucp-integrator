using System.Text.Json.Nodes;
using Moq;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Connectors;
using UcpIntegrator.Application.Connectors.Commands.RunTest;
using UcpIntegrator.Application.Connectors.Diagnostics;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Application.UnitTests.Connectors;

public sealed class RunTestCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private readonly Mock<IConnectorRepository> _connectors = new();
    private readonly Mock<IConnectorReadService> _reads = new();
    private readonly Mock<IDefinitionSyntaxChecker> _syntax = new();
    private readonly Mock<IOperationExecutor> _executor = new();
    private readonly Mock<ISampleInputRenderer> _renderer = new();
    private readonly Mock<ITestRunStore> _runs = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly List<string> _calls = [];
    private Connector _connector = Connector.Create("Shop", ConnectorFixtures.MockShop, Now).Value;

    public RunTestCommandHandlerTests()
    {
        _connectors.Setup(c => c.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _connector);
        _syntax.Setup(s => s.Check(It.IsAny<ConnectorDefinition>())).Returns([]);
        _executor.Setup(e => e.ExecuteAsync(It.IsAny<ConnectorDefinition>(), It.IsAny<string>(), It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConnectorDefinition _, string key, JsonObject _, CancellationToken _) =>
                new OperationExecution(ConnectorFixtures.Recorded[key].Output.DeepClone(), null, null, TimeSpan.Zero));
        _renderer.Setup(r => r.Render(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, JsonNode>>(), It.IsAny<CancellationToken>()))
            .Returns((string template, IReadOnlyDictionary<string, JsonNode> results, CancellationToken _) =>
                Result.Success((JsonObject)ConnectorFixtures.Recorded[KeyOf(template)].Input.DeepClone()));
        _reads.Setup(r => r.ListTestRunsAsync(It.IsAny<int>(), null, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _runs.Setup(r => r.AddAsync(It.IsAny<TestRun>(), It.IsAny<CancellationToken>())).Callback(() => _calls.Add("store")).Returns(Task.CompletedTask);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<Error>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("save")).ReturnsAsync(Result.Success());
    }

    [Fact]
    public async Task FullRunThatPasses_StoresTheRunThenMarksTheDraftTested()
    {
        var result = await Handle(new RunTestCommand(1, null));

        result.Value.Run.Passed.Should().BeTrue();
        result.Value.Run.Results.Should().HaveCount(OperationCatalog.All.Count);
        result.Value.VersionStatus.Should().Be(ConnectorVersionStatus.Tested);
        _calls.Should().Equal("store", "save");
    }

    [Fact]
    public async Task FullRunThatFails_IsStoredButLeavesTheDraftAsItWas()
    {
        _executor.Setup(e => e.ExecuteAsync(It.IsAny<ConnectorDefinition>(), OperationKeys.OrderCancel, It.IsAny<JsonObject>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OperationExecution(null, new(FailureStage.Platform, "conflict", "no"), null, TimeSpan.Zero));

        var result = await Handle(new RunTestCommand(1, null));

        result.Value.Run.Passed.Should().BeFalse();
        result.Value.VersionStatus.Should().Be(ConnectorVersionStatus.Draft);
        _calls.Should().Equal("store");
    }

    [Fact]
    public async Task FullRun_WhenTheDraftChangedMeanwhile_ReportsItStillAsADraft()
    {
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<Error>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(ConnectorErrors.DefinitionChangedDuringTest));

        var result = await Handle(new RunTestCommand(1, null));

        result.Value.VersionStatus.Should().Be(ConnectorVersionStatus.Draft);
    }

    [Fact]
    public async Task SingleOperation_NeverMarksTheDraftTested()
    {
        var result = await Handle(new RunTestCommand(1, OperationKeys.CatalogSearch));

        result.Value.Run.Kind.Should().Be(TestRunKind.Operation);
        result.Value.Run.Results.Should().ContainSingle().Which.Passed.Should().BeTrue();
        result.Value.VersionStatus.Should().Be(ConnectorVersionStatus.Draft);
        _calls.Should().Equal("store");
    }

    [Fact]
    public async Task SingleOperation_OnAFreshDraft_BuildsOnTheSourceVersionsResults()
    {
        _connector.MarkTested(1, 1, Now);
        _connector.Publish(1, Now);
        _connector.StartDraft(null, Now);
        var earlier = new TestRun(Guid.NewGuid(), Guid.NewGuid(), 1, 1, TestRunKind.Full, true, Now, Now,
        [
            CartCreated("http://shop.test/api/v1/carts"),
        ]);
        _reads.Setup(r => r.ListTestRunsAsync(1, null, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([earlier]);
        IReadOnlyDictionary<string, JsonNode>? seen = null;
        _renderer.Setup(r => r.Render(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, JsonNode>>(), It.IsAny<CancellationToken>()))
            .Callback((string _, IReadOnlyDictionary<string, JsonNode> results, CancellationToken _) => seen = results)
            .Returns(Result.Success((JsonObject)ConnectorFixtures.Recorded[OperationKeys.CartGet].Input.DeepClone()));

        var result = await Handle(new RunTestCommand(2, OperationKeys.CartGet));

        result.Value.Run.Passed.Should().BeTrue();
        seen.Should().ContainKey("cart_create");
    }

    [Fact]
    public async Task SingleOperation_DoesNotReuseResultsRecordedAgainstAnotherShop()
    {
        var earlier = new TestRun(Guid.NewGuid(), Guid.NewGuid(), 1, 1, TestRunKind.Full, true, Now, Now,
        [
            CartCreated("https://old-shop.example/api/v1/carts"),
        ]);
        _reads.Setup(r => r.ListTestRunsAsync(1, null, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([earlier]);
        IReadOnlyDictionary<string, JsonNode>? seen = null;
        _renderer.Setup(r => r.Render(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, JsonNode>>(), It.IsAny<CancellationToken>()))
            .Callback((string _, IReadOnlyDictionary<string, JsonNode> results, CancellationToken _) => seen = results)
            .Returns(Result.Success((JsonObject)ConnectorFixtures.Recorded[OperationKeys.CartGet].Input.DeepClone()));

        await Handle(new RunTestCommand(1, OperationKeys.CartGet));

        seen.Should().NotContainKey("cart_create");
    }

    [Theory]
    [InlineData("http://shop.test/api/v1/carts", true)]
    [InlineData("http://shop.test/api/v1", true)]
    [InlineData("http://shop.test/api/v10/carts", false)]
    [InlineData("https://shop.test/api/v1/carts", false)]
    [InlineData("http://shop.test:8080/api/v1/carts", false)]
    [InlineData(null, false)]
    public void RecordedUrl_BelongsToTheCurrentTarget_OnlyUnderTheBaseUrl(string? url, bool under) =>
        RunTestCommandHandler.IsUnder(url, "http://shop.test/api/v1").Should().Be(under);

    [Fact]
    public async Task DefinitionWithProblems_IsNotRun()
    {
        _syntax.Setup(s => s.Check(It.IsAny<ConnectorDefinition>())).Returns([new DefinitionProblem("/baseUrl", "bad")]);

        var result = await Handle(new RunTestCommand(1, null));

        result.Error.Should().Be(ConnectorUseCaseErrors.DefinitionHasProblems);
        _calls.Should().BeEmpty();
    }

    [Fact]
    public async Task UndefinedOperation_IsRejected()
    {
        var definition = ConnectorFixtures.MockShop with
        {
            Operations = ConnectorFixtures.MockShop.Operations.Where(o => o.Key != OperationKeys.OrderCancel).ToDictionary(),
        };
        _connector = Connector.Create("Shop", definition, Now).Value;

        var result = await Handle(new RunTestCommand(1, OperationKeys.OrderCancel));

        result.Error.Should().Be(ConnectorUseCaseErrors.OperationNotDefined);
    }

    private static OperationTestResult CartCreated(string url) =>
        new(OperationKeys.CartCreate, true, null, ConnectorFixtures.Recorded[OperationKeys.CartCreate].Output, null,
            new HttpExchange(new HttpRequestRecord("POST", url, new Dictionary<string, string>(), null), null), 1);

    private static string KeyOf(string template) =>
        UcpIntegrator.Application.Connectors.Canonical.OperationContracts.All.First(c => c.DefaultSampleInput == template).Key;

    private Task<Result<Application.Connectors.Dtos.TestRunResultDto>> Handle(RunTestCommand command) =>
        new RunTestCommandHandler(
            _connectors.Object,
            _reads.Object,
            new DefinitionDiagnostics(_syntax.Object),
            new TestRunner(_executor.Object, _renderer.Object),
            _runs.Object,
            _unitOfWork.Object,
            new FixedClock()).HandleAsync(command, CancellationToken.None);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
