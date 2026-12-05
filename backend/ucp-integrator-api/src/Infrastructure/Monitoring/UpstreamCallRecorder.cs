using System.Collections.Concurrent;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>
/// Counts live connector calls into one-minute buckets per operation (ADR-0018), and records the OpenTelemetry metric.
/// <see cref="UpstreamStatsFlusher"/> adds the buckets to Postgres; nothing here waits on storage.
/// </summary>
internal sealed class UpstreamCallRecorder(TimeProvider clock) : IUpstreamCallRecorder
{
    private readonly ConcurrentDictionary<(DateTimeOffset Bucket, string Operation), Tally> _pending = new();

    public void Record(string operation, UpstreamCallOutcome outcome, TimeSpan duration)
    {
        GatewayMetrics.RecordUpstream(operation, Name(outcome), duration);

        var now = clock.GetUtcNow();
        var bucket = new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerMinute), TimeSpan.Zero);
        _pending.GetOrAdd((bucket, operation), _ => new Tally()).Add(outcome, (int)Math.Min(int.MaxValue, duration.TotalMilliseconds));
    }

    /// <summary>Takes everything counted so far, leaving the recorder empty.</summary>
    public IReadOnlyList<UpstreamCallStatRow> Drain()
    {
        List<UpstreamCallStatRow> rows = [];
        foreach (var key in _pending.Keys)
        {
            if (_pending.TryRemove(key, out var tally))
            {
                rows.Add(tally.ToRow(key.Bucket, key.Operation));
            }
        }

        return rows;
    }

    /// <summary>Puts back rows that could not be written, so the next flush tries them again.</summary>
    public void Restore(IEnumerable<UpstreamCallStatRow> rows)
    {
        foreach (var row in rows)
        {
            _pending.GetOrAdd((row.BucketStart, row.Operation), _ => new Tally()).Merge(row);
        }
    }

    private static string Name(UpstreamCallOutcome outcome) => outcome switch
    {
        UpstreamCallOutcome.Success => "success",
        UpstreamCallOutcome.PlatformError => "platform_error",
        UpstreamCallOutcome.TransportError => "transport_error",
        _ => "mapping_error",
    };

    private sealed class Tally
    {
        private readonly Lock _gate = new();
        private int _calls;
        private int _platformErrors;
        private int _transportErrors;
        private int _mappingErrors;
        private long _totalMs;
        private int _maxMs;

        public void Add(UpstreamCallOutcome outcome, int ms)
        {
            lock (_gate)
            {
                _calls++;
                _totalMs += ms;
                _maxMs = Math.Max(_maxMs, ms);
                switch (outcome)
                {
                    case UpstreamCallOutcome.PlatformError:
                        _platformErrors++;
                        break;
                    case UpstreamCallOutcome.TransportError:
                        _transportErrors++;
                        break;
                    case UpstreamCallOutcome.MappingError:
                        _mappingErrors++;
                        break;
                }
            }
        }

        public void Merge(UpstreamCallStatRow row)
        {
            lock (_gate)
            {
                _calls += row.Calls;
                _platformErrors += row.PlatformErrors;
                _transportErrors += row.TransportErrors;
                _mappingErrors += row.MappingErrors;
                _totalMs += row.TotalMs;
                _maxMs = Math.Max(_maxMs, row.MaxMs);
            }
        }

        public UpstreamCallStatRow ToRow(DateTimeOffset bucket, string operation)
        {
            lock (_gate)
            {
                return new UpstreamCallStatRow
                {
                    BucketStart = bucket,
                    Operation = operation,
                    Calls = _calls,
                    PlatformErrors = _platformErrors,
                    TransportErrors = _transportErrors,
                    MappingErrors = _mappingErrors,
                    TotalMs = _totalMs,
                    MaxMs = _maxMs,
                };
            }
        }
    }
}
