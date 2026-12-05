namespace UcpIntegrator.Infrastructure.Connectors.Persistence;

internal sealed class StoredTestRun
{
    public Guid Id { get; init; }

    public Guid VersionId { get; init; }

    public int VersionNumber { get; init; }

    public int DefinitionRevision { get; init; }

    public required string Kind { get; init; }

    public bool Passed { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset FinishedAt { get; init; }

    /// <summary>The operations the run exercised, so runs can be found by operation without opening the results.</summary>
    public required string[] OperationKeys { get; init; }

    public required string Results { get; init; }
}
