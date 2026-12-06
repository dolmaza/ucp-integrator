using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>
/// Counts live connector calls into one-minute buckets per operation (ADR-0018), and records the OpenTelemetry metric.
/// <see cref="UpstreamStatsFlusher"/> adds the buckets to Postgres; nothing here waits on storage. One lock covers
/// counting and draining, so a call counted while a flush takes the buckets lands either in that flush or the next.
/// </summary>
internal sealed class UpstreamCallRecorder(TimeProvider clock) : IUpstreamCallRecorder
{
    private readonly Lock _gate = new();
    private Dictionary<(DateTimeOffset Bucket, string Operation), Tally> _pending = [];

    public void Record(string operation, UpstreamCallOutcome outcome, TimeSpan duration)
    {
        GatewayMetrics.RecordUpstream(operation, Name(outcome), duration);

        var now = clock.GetUtcNow();
        var bucket = new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerMinute), TimeSpan.Zero);
        var ms = (int)Math.Min(int.MaxValue, duration.TotalMilliseconds);
        lock (_gate)
        {
            TallyFor(bucket, operation).Add(outcome, ms);
        }
    }

    /// <summary>Takes everything counted so far, leaving the recorder empty.</summary>
    public IReadOnlyList<UpstreamCallStatRow> Drain()
    {
        Dictionary<(DateTimeOffset Bucket, string Operation), Tally> taken;
        lock (_gate)
        {
            taken = _pending;
            _pending = [];
        }

        return [.. taken.Select(entry => entry.Value.ToRow(entry.Key.Bucket, entry.Key.Operation))];
    }

    /// <summary>Puts back rows that could not be written, so the next flush tries them again.</summary>
    public void Restore(IEnumerable<UpstreamCallStatRow> rows)
    {
        lock (_gate)
        {
            foreach (var row in rows)
            {
                TallyFor(row.BucketStart, row.Operation).Merge(row);
            }
        }
    }

    private Tally TallyFor(DateTimeOffset bucket, string operation)
    {
        if (!_pending.TryGetValue((bucket, operation), out var tally))
        {
            tally = new Tally();
            _pending[(bucket, operation)] = tally;
        }

        return tally;
    }

    private static string Name(UpstreamCallOutcome outcome) => outcome switch
    {
        UpstreamCallOutcome.Success => "success",
        UpstreamCallOutcome.PlatformError => "platform_error",
        UpstreamCallOutcome.TransportError => "transport_error",
        _ => "mapping_error",
    };

    /// <summary>Guarded by the recorder's lock until drained; read once, by the flush, after that.</summary>
    private sealed class Tally
    {
        private int _calls;
        private int _platformErrors;
        private int _transportErrors;
        private int _mappingErrors;
        private long _totalMs;
        private int _maxMs;

        public void Add(UpstreamCallOutcome outcome, int ms)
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

        public void Merge(UpstreamCallStatRow row)
        {
            _calls += row.Calls;
            _platformErrors += row.PlatformErrors;
            _transportErrors += row.TransportErrors;
            _mappingErrors += row.MappingErrors;
            _totalMs += row.TotalMs;
            _maxMs = Math.Max(_maxMs, row.MaxMs);
        }

        public UpstreamCallStatRow ToRow(DateTimeOffset bucket, string operation)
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
