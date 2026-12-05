using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Application.Connectors.Dtos;

/// <param name="VersionStatus">The version's status after the run: a passing full run moves a draft to Tested.</param>
public sealed record TestRunResultDto(TestRun Run, ConnectorVersionStatus VersionStatus);
