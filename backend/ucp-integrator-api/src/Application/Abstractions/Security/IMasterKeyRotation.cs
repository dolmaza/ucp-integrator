namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>
/// Moving everything the master key seals onto a new key (security review M8): the vault's secrets and every sealed
/// column. The new key is configured as current and the old one as previous; this is the step in between.
/// </summary>
public interface IMasterKeyRotation
{
    Task<MasterKeyStatus> StatusAsync(CancellationToken cancellationToken);

    /// <summary>Seals again, under the current key, everything a previous key sealed. Safe to run twice, and to stop and run again.</summary>
    Task<ResealReport> ResealAsync(CancellationToken cancellationToken);
}

/// <param name="CurrentKeyId">The id of the key that seals now.</param>
/// <param name="PreviousKeyIds">Keys still held to open older values.</param>
/// <param name="Stores">For each place sealed values are kept, how many each key seals.</param>
/// <param name="Stale">How many values are not under the current key. Zero means the previous keys can be removed.</param>
public sealed record MasterKeyStatus(string CurrentKeyId, IReadOnlyList<string> PreviousKeyIds, IReadOnlyList<SealedStoreStatus> Stores, long Stale);

/// <param name="Store">The table and column, or <c>vault_secrets</c>.</param>
/// <param name="ByKey">Counts by key id; <c>legacy</c> stands for values written before ids were recorded.</param>
public sealed record SealedStoreStatus(string Store, IReadOnlyDictionary<string, long> ByKey);

/// <param name="Unreadable">Values no held key opens; they are left as they are. The key that sealed them is missing.</param>
/// <param name="RehashedPhones">Identity links whose phone hash was made again under the current key.</param>
public sealed record ResealReport(long Resealed, long Unreadable, long RehashedPhones, MasterKeyStatus Status);
