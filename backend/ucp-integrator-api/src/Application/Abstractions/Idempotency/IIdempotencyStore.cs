namespace UcpIntegrator.Application.Abstractions.Idempotency;

/// <summary>
/// Remembers the response to each <c>Idempotency-Key</c> so a retried request gets the same answer without running
/// twice (UCP signatures.md, Replay Protection). The store fails closed: when it can't answer, nothing runs.
/// </summary>
/// <remarks>
/// A claim is a lease held by a token. The request that holds it renews the lease while it runs, so a slow request
/// does not lose its key to a retry; and only the holder can complete or release it, so a request that did lose its
/// lease can never overwrite or free a key someone else now holds.
/// </remarks>
public interface IIdempotencyStore
{
    /// <summary>Claims <paramref name="key"/> for a request whose body hashes to <paramref name="requestHash"/>.</summary>
    Task<IdempotencyClaim> ClaimAsync(string key, string requestHash, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>Extends the lease; false when <paramref name="token"/> no longer holds the key.</summary>
    Task<bool> RenewAsync(string key, string token, TimeSpan lease, CancellationToken cancellationToken);

    Task CompleteAsync(string key, string token, string requestHash, StoredResponse response, TimeSpan retention, CancellationToken cancellationToken);

    /// <summary>Gives the key up after a failure, so a retry can run the request again.</summary>
    Task ReleaseAsync(string key, string token, CancellationToken cancellationToken);
}
