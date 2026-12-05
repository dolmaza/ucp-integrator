using UcpIntegrator.Application.Connectors.Testing;

namespace UcpIntegrator.Application.Abstractions.Connectors;

public interface ITestRunStore
{
    Task AddAsync(TestRun run, CancellationToken cancellationToken);
}
