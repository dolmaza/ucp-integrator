namespace UcpIntegrator.Application.Abstractions.Idempotency;

/// <summary>
/// Remembers the response to each <c>Idempotency-Key</c> so a retried request gets the same answer without running
/// twice (UCP signatures.md, Replay Protection). The store fails closed: when it can't answer, nothing runs.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>Claims <paramref name="key"/> for a request whose body hashes to <paramref name="requestHash"/>.</summary>
    Task<IdempotencyClaim> ClaimAsync(string key, string requestHash, TimeSpan claimTimeout, CancellationToken cancellationToken);

    Task CompleteAsync(string key, string requestHash, StoredResponse response, TimeSpan retention, CancellationToken cancellationToken);

    /// <summary>Gives the key up after a failure, so a retry can run the request again.</summary>
    Task ReleaseAsync(string key, CancellationToken cancellationToken);
}
