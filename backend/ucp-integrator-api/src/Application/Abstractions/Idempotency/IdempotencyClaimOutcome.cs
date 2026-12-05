namespace UcpIntegrator.Application.Abstractions.Idempotency;

public enum IdempotencyClaimOutcome
{
    /// <summary>First use of the key: run the request and store its response.</summary>
    Claimed,

    /// <summary>Seen before with the same body: answer with the stored response.</summary>
    Replay,

    /// <summary>Seen before with a different body: refuse with 409.</summary>
    PayloadMismatch,

    /// <summary>The first request with this key is still running.</summary>
    InProgress,

    /// <summary>The store could not be reached; fail closed with 503.</summary>
    StoreUnavailable,
}
