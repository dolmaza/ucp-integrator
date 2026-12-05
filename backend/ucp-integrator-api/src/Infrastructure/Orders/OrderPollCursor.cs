namespace UcpIntegrator.Infrastructure.Orders;

/// <summary>A row of <c>order_poll_cursors</c>: where polling stopped for one connector version.</summary>
internal sealed class OrderPollCursor
{
    public int ConnectorVersion { get; init; }

    public string? Cursor { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }
}
