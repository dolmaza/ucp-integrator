namespace UcpIntegrator.Application.Connectors.Queries.ListTestRuns;

/// <param name="OperationKey">Only runs that exercised this operation.</param>
public sealed record ListTestRunsQuery(int VersionNumber, string? OperationKey, int Limit = 10);
