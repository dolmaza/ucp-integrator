namespace UcpIntegrator.Application.Orders;

/// <summary>Where order polling stopped, per published connector version (cursors mean nothing across versions).</summary>
public interface IOrderPollCursorStore
{
    Task<string?> GetAsync(int connectorVersion, CancellationToken cancellationToken);

    Task SetAsync(int connectorVersion, string? cursor, CancellationToken cancellationToken);
}
