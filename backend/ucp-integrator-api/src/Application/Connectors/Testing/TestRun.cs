namespace UcpIntegrator.Application.Connectors.Testing;

/// <param name="VersionId">Ties the run to the version itself: a discarded draft's number can be used again.</param>
/// <param name="DefinitionRevision">The exact draft revision the run exercised.</param>
public sealed record TestRun(
    Guid Id,
    Guid VersionId,
    int VersionNumber,
    int DefinitionRevision,
    TestRunKind Kind,
    bool Passed,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    IReadOnlyList<OperationTestResult> Results);
