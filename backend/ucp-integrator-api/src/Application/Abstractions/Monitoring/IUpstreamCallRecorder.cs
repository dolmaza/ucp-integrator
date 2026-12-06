namespace UcpIntegrator.Application.Abstractions.Monitoring;

/// <summary>Counts live connector calls per operation for the upstream health view (ADR-0018). Never waits on storage.</summary>
public interface IUpstreamCallRecorder
{
    void Record(string operation, UpstreamCallOutcome outcome, TimeSpan duration);
}

public enum UpstreamCallOutcome
{
    /// <summary>The platform answered and the answer mapped.</summary>
    Success,

    /// <summary>The platform answered with an error the connector maps (not found, out of stock, declined).</summary>
    PlatformError,

    /// <summary>No usable answer: unreachable, timed out, or too large.</summary>
    TransportError,

    /// <summary>The answer did not fit the mapping or the canonical contract, or the connector is misconfigured.</summary>
    MappingError,
}
