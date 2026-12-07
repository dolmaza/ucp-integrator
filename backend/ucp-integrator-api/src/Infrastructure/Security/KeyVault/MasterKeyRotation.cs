using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Infrastructure.Connectors.Persistence;
using UcpIntegrator.Infrastructure.Linking;
using UcpIntegrator.Infrastructure.Monitoring;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.Security.KeyVault;

/// <summary>A column of sealed values, and the purpose they are sealed for (it is bound into each one).</summary>
internal sealed record SealedColumn(string Table, string Column, string Purpose)
{
    public string Store => $"{Table}.{Column}";
}

/// <summary>
/// Re-seals what the master key protects (security review M8). Sealed columns are walked in batches, each value
/// opened with the key that sealed it and sealed again under the current one; a row changed meanwhile is left for the
/// next pass. Hashes cannot be re-sealed: an identity link's phone hash is made again from its sealed profile.
/// </summary>
internal sealed class MasterKeyRotation(NpgsqlDataSource dataSource, PiiProtector pii, MasterKeyRing ring, VaultStore vault) : IMasterKeyRotation
{
    public const string VaultStoreName = "vault_secrets";
    public const string Legacy = "legacy";

    private const int BatchSize = 200;

    /// <summary>
    /// Every column <see cref="PiiProtector"/> seals. A new sealed column must be added here, or a rotation leaves it
    /// behind: a test compares this list with the columns that hold sealed values.
    /// </summary>
    public static readonly IReadOnlyList<SealedColumn> Columns =
    [
        new("identity_links", "sealed_profile", LinkedProfiles.Purpose),
        new("oauth_authorization_requests", "sealed_phone", LinkedProfiles.PhonePurpose),
        new("oauth_authorization_requests", "sealed_profile", LinkedProfiles.Purpose),
        new("oauth_tokens", "sealed_successor", OAuthTokenService.SuccessorPurpose),
        new("audit_entries", "request_sealed", AuditLogWriter.RequestPurpose),
        new("audit_entries", "response_sealed", AuditLogWriter.ResponsePurpose),
        new("connector_test_runs", "results", TestRunStore.ResultsPurpose),
        new("checkout_order_snapshots", "content", Shopping.OrderSnapshotStore.Purpose),
        new("webhook_payloads", "content", Webhooks.WebhookPayloadStore.Purpose),
    ];

    public async Task<MasterKeyStatus> StatusAsync(CancellationToken cancellationToken)
    {
        List<SealedStoreStatus> stores = [];
        var secrets = await vault.CountByKeyAsync(cancellationToken);
        stores.Add(new SealedStoreStatus(VaultStoreName, secrets.ToDictionary(s => s.Key.Length == 0 ? Legacy : s.Key, s => (long)s.Value)));

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        foreach (var column in Columns)
        {
            // pii2:<key id>:… names its key; anything else sealed is from before ids were written.
            var counts = await connection.QueryAsync<(string Key, long Count)>(new CommandDefinition(
                $"""
                select case when {column.Column} like 'pii2:%' then split_part({column.Column}, ':', 2) else '{Legacy}' end as key, count(*) as count
                from {column.Table} where {column.Column} is not null group by 1
                """,
                cancellationToken: cancellationToken));
            stores.Add(new SealedStoreStatus(column.Store, counts.ToDictionary(c => c.Key, c => c.Count)));
        }

        var stale = stores.Sum(s => s.ByKey.Where(k => k.Key != ring.Current.Id).Sum(k => k.Value));
        return new MasterKeyStatus(ring.Current.Id, [.. ring.Previous.Select(k => k.Id)], stores, stale);
    }

    public async Task<ResealReport> ResealAsync(CancellationToken cancellationToken)
    {
        var (resealed, unreadable) = await vault.ResealAsync(cancellationToken);
        long total = resealed, lost = unreadable;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        foreach (var column in Columns)
        {
            var (done, failed) = await ResealAsync(connection, column, cancellationToken);
            total += done;
            lost += failed;
        }

        var rehashed = await RehashPhonesAsync(connection, cancellationToken);
        return new ResealReport(total, lost, rehashed, await StatusAsync(cancellationToken));
    }

    private async Task<(long Resealed, long Unreadable)> ResealAsync(NpgsqlConnection connection, SealedColumn column, CancellationToken cancellationToken)
    {
        long resealed = 0, unreadable = 0;
        var after = "(0,0)";
        while (true)
        {
            // ctid addresses the row whatever its key is. An updated row moves to a new ctid, where it is already
            // under the current key and no longer matches.
            var batch = (await connection.QueryAsync<(string Ctid, string Sealed)>(new CommandDefinition(
                $"""
                select ctid::text as ctid, {column.Column} as sealed from {column.Table}
                where {column.Column} is not null and {column.Column} not like @current and ctid > @after::tid
                order by ctid limit {BatchSize}
                """,
                new { current = pii.CurrentPrefix + "%", after },
                cancellationToken: cancellationToken))).AsList();
            if (batch.Count == 0)
            {
                return (resealed, unreadable);
            }

            foreach (var (ctid, sealedText) in batch)
            {
                after = ctid;
                if (pii.Open(sealedText, column.Purpose) is not { } plaintext)
                {
                    unreadable++;
                    continue;
                }

                // Only if the row still holds what was read: a value written meanwhile is already under the current key.
                resealed += await connection.ExecuteAsync(new CommandDefinition(
                    $"update {column.Table} set {column.Column} = @fresh where ctid = @ctid::tid and {column.Column} = @sealedText",
                    new { fresh = pii.Seal(plaintext, column.Purpose), ctid, sealedText },
                    cancellationToken: cancellationToken));
            }
        }
    }

    /// <summary>
    /// The phone hash is keyed by the master key and has no key id of its own. Each link's hash is made again from the
    /// phone in its sealed profile; a hash that is already right is not touched.
    /// </summary>
    private async Task<long> RehashPhonesAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var protector = new LinkingProtector(pii);
        var links = await connection.QueryAsync<(Guid Id, string SealedProfile, string? PhoneHash)>(new CommandDefinition(
            "select id, sealed_profile as sealedprofile, phone_hash as phonehash from identity_links where sealed_profile is not null",
            cancellationToken: cancellationToken));
        long rehashed = 0;
        foreach (var link in links)
        {
            if (protector.OpenProfile(link.SealedProfile)?.Phone is not { Length: > 0 } phone)
            {
                continue;
            }

            var hash = protector.HashPhone(phone);
            if (!string.Equals(hash, link.PhoneHash, StringComparison.Ordinal))
            {
                rehashed += await connection.ExecuteAsync(new CommandDefinition(
                    "update identity_links set phone_hash = @hash where id = @Id", new { hash, link.Id }, cancellationToken: cancellationToken));
            }
        }

        return rehashed;
    }
}
