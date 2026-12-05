namespace UcpIntegrator.Application.Abstractions.Commerce;

/// <summary>The published connector version, ready to serve agents through the canonical ports.</summary>
public interface IActiveConnector
{
    /// <returns>The ports, or <c>null</c> when no version is published yet.</returns>
    Task<CommercePorts?> GetAsync(CancellationToken cancellationToken);
}
