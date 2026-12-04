using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Domain.Connectors;

/// <summary>
/// The store connector and its version history. Versions move Draft → Tested → Published; a published version
/// never changes again, at most one draft is open at a time, and rolling back re-activates an earlier
/// published version instead of rewriting history.
/// </summary>
public sealed class Connector : AggregateRoot<ConnectorId>
{
    public const int MaxNameLength = 100;

    private readonly List<ConnectorVersion> _versions = [];

    private Connector(ConnectorId id, string name, DateTimeOffset now)
        : base(id)
    {
        Name = name;
        CreatedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private Connector()
        : base(default)
    {
        Name = string.Empty;
    }

    public string Name { get; private set; }

    /// <summary>Optimistic concurrency token: bumps on every change, so concurrent editors cannot overwrite each other.</summary>
    public int Revision { get; private set; } = 1;

    public int? ActiveVersionNumber { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public IReadOnlyList<ConnectorVersion> Versions => _versions;

    public ConnectorVersion? ActiveVersion => ActiveVersionNumber is { } n ? Find(n) : null;

    public ConnectorVersion? OpenDraft => _versions.SingleOrDefault(v => v.IsOpenDraft);

    public static Result<Connector> Create(string name, ConnectorDefinition initialDraft, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
        {
            return ConnectorErrors.NameRequired;
        }

        var connector = new Connector(ConnectorId.New(), name.Trim(), now);
        connector._versions.Add(ConnectorVersion.Draft(1, initialDraft, basedOn: null, now));
        return connector;
    }

    public Result EnsureRevision(int expectedRevision) =>
        expectedRevision == Revision ? Result.Success() : Result.Failure(ConnectorErrors.StaleRevision);

    /// <summary>Opens a draft copied from <paramref name="fromVersion"/>, or from the live version, or the latest one.</summary>
    public Result<ConnectorVersion> StartDraft(int? fromVersion, DateTimeOffset now)
    {
        if (OpenDraft is not null)
        {
            return ConnectorErrors.DraftAlreadyOpen;
        }

        var source = fromVersion is { } n ? Find(n) : ActiveVersion ?? _versions[^1];
        if (source is null)
        {
            return ConnectorErrors.VersionNotFound;
        }

        var draft = ConnectorVersion.Draft(_versions.Max(v => v.Number) + 1, source.Definition, source.Number, now);
        _versions.Add(draft);
        Touch();
        return draft;
    }

    public Result UpdateDraft(int number, ConnectorDefinition definition, DateTimeOffset now)
    {
        var draft = FindOpenDraft(number);
        if (draft.IsFailure)
        {
            return draft;
        }

        draft.Value.Replace(definition, now);
        Touch();
        return Result.Success();
    }

    public Result DiscardDraft(int number)
    {
        var draft = FindOpenDraft(number);
        if (draft.IsFailure)
        {
            return draft;
        }

        _versions.Remove(draft.Value);
        Touch();
        return Result.Success();
    }

    /// <summary>
    /// Records a full test run that passed. It only counts for the definition revision it ran against, so an
    /// edit made while the test was running sends the draft back to be tested again.
    /// </summary>
    public Result MarkTested(int number, int testedDefinitionRevision, DateTimeOffset now)
    {
        var draft = FindOpenDraft(number);
        if (draft.IsFailure)
        {
            return draft;
        }

        if (draft.Value.DefinitionRevision != testedDefinitionRevision)
        {
            return Result.Failure(ConnectorErrors.DefinitionChangedDuringTest);
        }

        if (!draft.Value.Definition.DeriveManifest().IsComplete)
        {
            return Result.Failure(ConnectorErrors.ManifestIncomplete);
        }

        draft.Value.MarkTested(now);
        Touch();
        return Result.Success();
    }

    public Result Publish(int number, DateTimeOffset now)
    {
        var version = Find(number);
        if (version is null)
        {
            return Result.Failure(ConnectorErrors.VersionNotFound);
        }

        if (version.Status != ConnectorVersionStatus.Tested)
        {
            return Result.Failure(version.Status == ConnectorVersionStatus.Published ? ConnectorErrors.NotADraft : ConnectorErrors.NotTested);
        }

        if (!version.Definition.DeriveManifest().IsComplete)
        {
            return Result.Failure(ConnectorErrors.ManifestIncomplete);
        }

        version.MarkPublished(now);
        ActiveVersionNumber = number;
        Touch();
        return Result.Success();
    }

    public Result RollBackTo(int number)
    {
        var version = Find(number);
        if (version is null)
        {
            return Result.Failure(ConnectorErrors.VersionNotFound);
        }

        if (version.Status != ConnectorVersionStatus.Published)
        {
            return Result.Failure(ConnectorErrors.NeverPublished);
        }

        if (ActiveVersionNumber == number)
        {
            return Result.Failure(ConnectorErrors.AlreadyActive);
        }

        ActiveVersionNumber = number;
        Touch();
        return Result.Success();
    }

    public ConnectorVersion? Find(int number) => _versions.SingleOrDefault(v => v.Number == number);

    private Result<ConnectorVersion> FindOpenDraft(int number) => Find(number) switch
    {
        null => ConnectorErrors.VersionNotFound,
        { IsOpenDraft: false } => ConnectorErrors.NotADraft,
        var draft => draft,
    };

    private void Touch() => Revision++;
}
