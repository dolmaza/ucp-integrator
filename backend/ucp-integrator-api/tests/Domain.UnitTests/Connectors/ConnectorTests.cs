using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Domain.UnitTests.Connectors;

public sealed class ConnectorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_OpensVersionOneAsADraft()
    {
        var connector = Connector.Create("  Woo store ", TestDefinitions.Complete(), Now).Value;

        connector.Name.Should().Be("Woo store");
        connector.Versions.Should().ContainSingle().Which.Status.Should().Be(ConnectorVersionStatus.Draft);
        connector.OpenDraft!.Number.Should().Be(1);
        connector.ActiveVersion.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutName_Fails(string name) =>
        Connector.Create(name, TestDefinitions.Complete(), Now).Error.Should().Be(ConnectorErrors.NameRequired);

    [Fact]
    public void Publish_RequiresAPassingTestRun()
    {
        var connector = Connector.Create("Store", TestDefinitions.Complete(), Now).Value;

        connector.Publish(1, Now).Error.Should().Be(ConnectorErrors.NotTested);
    }

    [Fact]
    public void TestedDraft_PublishesAndBecomesLive()
    {
        var connector = Published();

        connector.ActiveVersion!.Number.Should().Be(1);
        connector.ActiveVersion.Status.Should().Be(ConnectorVersionStatus.Published);
        connector.ActiveVersion.PublishedAt.Should().Be(Now);
        connector.OpenDraft.Should().BeNull();
    }

    [Fact]
    public void MarkTested_RefusesAnIncompleteManifest()
    {
        var connector = Connector.Create("Store", TestDefinitions.Required(), Now).Value;

        connector.MarkTested(1, testedDefinitionRevision: 1, Now).Error.Should().Be(ConnectorErrors.ManifestIncomplete);
    }

    [Fact]
    public void MarkTested_ForAnOlderRevision_IsRejected()
    {
        var connector = Connector.Create("Store", TestDefinitions.Complete(), Now).Value;
        connector.UpdateDraft(1, TestDefinitions.Complete() with { TimeoutSeconds = 20 }, Now);

        connector.MarkTested(1, testedDefinitionRevision: 1, Now).Error.Should().Be(ConnectorErrors.DefinitionChangedDuringTest);
    }

    [Fact]
    public void EditingATestedDraft_SendsItBackToDraft()
    {
        var connector = Connector.Create("Store", TestDefinitions.Complete(), Now).Value;
        connector.MarkTested(1, 1, Now);

        connector.UpdateDraft(1, TestDefinitions.Complete() with { TimeoutSeconds = 20 }, Now).IsSuccess.Should().BeTrue();

        connector.OpenDraft!.Status.Should().Be(ConnectorVersionStatus.Draft);
        connector.OpenDraft.TestedAt.Should().BeNull();
        connector.OpenDraft.DefinitionRevision.Should().Be(2);
    }

    [Fact]
    public void PublishedVersion_CannotBeEdited()
    {
        var connector = Published();

        connector.UpdateDraft(1, TestDefinitions.Complete(), Now).Error.Should().Be(ConnectorErrors.NotADraft);
        connector.DiscardDraft(1).Error.Should().Be(ConnectorErrors.NotADraft);
    }

    [Fact]
    public void StartDraft_CopiesTheLiveVersionByDefault()
    {
        var connector = Published();

        var draft = connector.StartDraft(fromVersion: null, Now).Value;

        draft.Number.Should().Be(2);
        draft.BasedOn.Should().Be(1);
        draft.Definition.Should().BeSameAs(connector.ActiveVersion!.Definition);
    }

    [Fact]
    public void StartDraft_WhileOneIsOpen_Fails()
    {
        var connector = Connector.Create("Store", TestDefinitions.Complete(), Now).Value;

        connector.StartDraft(null, Now).Error.Should().Be(ConnectorErrors.DraftAlreadyOpen);
    }

    [Fact]
    public void RollBack_ReactivatesAnEarlierPublishedVersion()
    {
        var connector = Published();
        connector.StartDraft(null, Now);
        connector.MarkTested(2, 1, Now);
        connector.Publish(2, Now);

        connector.RollBackTo(1).IsSuccess.Should().BeTrue();

        connector.ActiveVersionNumber.Should().Be(1);
        connector.Find(2)!.Status.Should().Be(ConnectorVersionStatus.Published);
    }

    [Fact]
    public void RollBack_ToTheLiveVersionOrADraft_Fails()
    {
        var connector = Published();
        connector.StartDraft(null, Now);

        connector.RollBackTo(1).Error.Should().Be(ConnectorErrors.AlreadyActive);
        connector.RollBackTo(2).Error.Should().Be(ConnectorErrors.NeverPublished);
        connector.RollBackTo(9).Error.Should().Be(ConnectorErrors.VersionNotFound);
    }

    [Fact]
    public void DiscardDraft_RemovesIt()
    {
        var connector = Published();
        connector.StartDraft(null, Now);

        connector.DiscardDraft(2).IsSuccess.Should().BeTrue();

        connector.Versions.Should().ContainSingle();
    }

    [Fact]
    public void EveryChange_BumpsTheRevision()
    {
        var connector = Connector.Create("Store", TestDefinitions.Complete(), Now).Value;
        var before = connector.Revision;

        connector.UpdateDraft(1, TestDefinitions.Complete(), Now);

        connector.Revision.Should().Be(before + 1);
        connector.EnsureRevision(before).Error.Should().Be(ConnectorErrors.StaleRevision);
        connector.EnsureRevision(before + 1).IsSuccess.Should().BeTrue();
    }

    private static Connector Published()
    {
        var connector = Connector.Create("Store", TestDefinitions.Complete(), Now).Value;
        connector.MarkTested(1, 1, Now).IsSuccess.Should().BeTrue();
        connector.Publish(1, Now).IsSuccess.Should().BeTrue();
        return connector;
    }
}
