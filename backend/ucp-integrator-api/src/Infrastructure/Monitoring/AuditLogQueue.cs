using System.Threading.Channels;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>
/// The audit log's in-memory queue (ADR-0018). Recording never waits: a full queue drops the entry and counts it, so
/// a slow or unavailable database cannot slow an agent's call.
/// </summary>
internal sealed class AuditLogQueue : IAuditLog
{
    public const int Capacity = 10_000;

    private readonly Channel<AuditRecord> _channel = Channel.CreateBounded<AuditRecord>(new BoundedChannelOptions(Capacity)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false,
    });

    public ChannelReader<AuditRecord> Reader => _channel.Reader;

    public void Record(AuditRecord record)
    {
        if (!_channel.Writer.TryWrite(record))
        {
            GatewayMetrics.RecordAuditDropped();
        }
    }
}
