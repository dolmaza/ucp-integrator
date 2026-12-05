using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Domain.Connectors;

public sealed class ConnectorVersion : Entity<Guid>
{
    private ConnectorVersion(Guid id, int number, ConnectorDefinition definition, int? basedOn, DateTimeOffset now)
        : base(id)
    {
        Number = number;
        Definition = definition;
        BasedOn = basedOn;
        Status = ConnectorVersionStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private ConnectorVersion()
        : base(Guid.Empty)
    {
        Definition = ConnectorDefinition.Empty;
    }

    public int Number { get; }

    public ConnectorVersionStatus Status { get; private set; }

    public ConnectorDefinition Definition { get; private set; }

    /// <summary>Increments on every edit, so a test result is only trusted for the exact definition it ran against.</summary>
    public int DefinitionRevision { get; private set; } = 1;

    public int? BasedOn { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? TestedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public bool IsOpenDraft => Status is ConnectorVersionStatus.Draft or ConnectorVersionStatus.Tested;

    internal static ConnectorVersion Draft(int number, ConnectorDefinition definition, int? basedOn, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), number, definition, basedOn, now);

    internal void Replace(ConnectorDefinition definition, DateTimeOffset now)
    {
        Definition = definition;
        DefinitionRevision++;
        Status = ConnectorVersionStatus.Draft;
        TestedAt = null;
        UpdatedAt = now;
    }

    internal void MarkTested(DateTimeOffset now)
    {
        Status = ConnectorVersionStatus.Tested;
        TestedAt = now;
        UpdatedAt = now;
    }

    internal void MarkPublished(DateTimeOffset now)
    {
        Status = ConnectorVersionStatus.Published;
        PublishedAt = now;
        UpdatedAt = now;
    }
}
