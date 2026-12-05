using UcpIntegrator.Application.Connectors.Dtos;
using UcpIntegrator.Application.Connectors.Testing;

namespace UcpIntegrator.Application.Abstractions.Connectors;

/// <summary>Read side of the connector (Dapper): rows straight to DTOs, no aggregate loading.</summary>
public interface IConnectorReadService
{
    Task<ConnectorRow?> GetConnectorAsync(CancellationToken cancellationToken);

    Task<VersionRow?> GetVersionAsync(int number, CancellationToken cancellationToken);

    /// <summary>Newest first.</summary>
    Task<IReadOnlyList<TestRun>> ListTestRunsAsync(int versionNumber, string? operationKey, int limit, CancellationToken cancellationToken);
}
