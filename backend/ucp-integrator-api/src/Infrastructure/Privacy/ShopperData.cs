using System.Data;
using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Privacy;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Infrastructure.Linking;
using UcpIntegrator.Infrastructure.Monitoring;
using UcpIntegrator.Infrastructure.Security.Pii;
using UcpIntegrator.Infrastructure.Shopping;
using UcpIntegrator.Infrastructure.Webhooks;

namespace UcpIntegrator.Infrastructure.Privacy;

/// <summary>
/// Finds a shopper's rows (security review L8). From the phone or the customer reference to their identity links;
/// from the links to every customer reference and phone they carry; from those to checkouts, orders, order webhooks,
/// sign-ins and the audit entries of calls about them.
/// <para>
/// A checkout made without a linked identity names no shopper outside its sealed snapshot, so it cannot be found this
/// way. It leaves with the retention purge.
/// </para>
/// </summary>
internal sealed class ShopperData(NpgsqlDataSource dataSource, PiiProtector pii) : IShopperData
{
    /// <summary>How long a completed charge keeps its customer reference whatever is erased: the daily limit's window.</summary>
    private static readonly TimeSpan DailyLimitWindow = TimeSpan.FromDays(1);

    private readonly LinkingProtector _protector = new(pii);

    public async Task<ShopperDataExport> ExportAsync(ShopperSubject subject, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var found = await FindAsync(connection, null, subject, cancellationToken);

        var links = found.Links.Select(l =>
        {
            var profile = _protector.OpenProfile(l.SealedProfile);
            return new ShopperLink(
                l.Id, l.CustomerRef, l.MaskedPhone, profile?.Phone, profile?.FullName, profile?.Email, l.Scopes, l.Locale, l.LinkedAt, l.LastUsedAt, l.RevokedAt);
        }).ToList();

        var signIns = (await connection.QueryAsync<ShopperSignIn>(new CommandDefinition(
            $"select id, status, masked_phone as maskedphone, masked_email as maskedemail, created_at as createdat from oauth_authorization_requests where {SignInFilter} order by created_at",
            found.Parameters, cancellationToken: cancellationToken))).AsList();

        var checkouts = (await connection.QueryAsync<CheckoutRow>(new CommandDefinition(
            """
            select c.id, c.status, c.currency, c.charged_amount_minor as chargedamountminor, c.platform_order_ref as platformorderref,
                   c.agent_profile_url as agentprofileurl, c.created_at as createdat, c.completed_at as completedat, s.content as snapshot
            from checkout_sessions c left join checkout_order_snapshots s on s.checkout_session_id = c.id
            where c.id = any(@checkoutIds) order by c.created_at
            """,
            found.Parameters, cancellationToken: cancellationToken))).AsList();

        var orders = (await connection.QueryAsync<ShopperOrder>(new CommandDefinition(
            "select id, checkout_session_id as checkoutid, state, platform_order_ref as platformorderref, created_at as createdat from orders where id = any(@orderIds) order by created_at",
            found.Parameters, cancellationToken: cancellationToken))).AsList();

        var webhooks = (await connection.QueryAsync<WebhookRow>(new CommandDefinition(
            """
            select d.id, d.order_id as orderid, d.url, d.status, d.created_at as createdat, p.content
            from webhook_deliveries d left join webhook_payloads p on p.delivery_id = d.id
            where d.order_id = any(@orderIds) order by d.created_at
            """,
            found.Parameters, cancellationToken: cancellationToken))).AsList();

        var calls = (await connection.QueryAsync<CallRow>(new CommandDefinition(
            """
            select id, occurred_at as occurredat, operation, resource_id as resourceid, status_code as statuscode,
                   request_masked as requestmasked, response_masked as responsemasked, request_sealed as requestsealed, response_sealed as responsesealed
            from audit_entries where resource_id = any(@resourceIds) order by occurred_at
            """,
            found.Parameters, cancellationToken: cancellationToken))).AsList();

        return new ShopperDataExport(
            found.CustomerRefs,
            links,
            signIns,
            [.. checkouts.Select(c => new ShopperCheckout(
                c.Id, c.Status, c.Currency, c.ChargedAmountMinor, c.PlatformOrderRef, c.AgentProfileUrl, c.CreatedAt, c.CompletedAt,
                Open(c.Snapshot, OrderSnapshotStore.Purpose)))],
            orders,
            [.. webhooks.Select(w => new ShopperWebhook(w.Id, w.OrderId, w.Url, w.Status, w.CreatedAt, Open(w.Content, WebhookPayloadStore.Purpose)))],
            [.. calls.Select(c => new ShopperCall(
                c.Id, c.OccurredAt, c.Operation, c.ResourceId, c.StatusCode,
                Open(c.RequestSealed, AuditLogWriter.RequestPurpose) ?? c.RequestMasked,
                Open(c.ResponseSealed, AuditLogWriter.ResponsePurpose) ?? c.ResponseMasked))]);
    }

    public async Task<ShopperErasure> EraseAsync(ShopperSubject subject, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var found = await FindAsync(connection, transaction, subject, cancellationToken);
        var parameters = found.Parameters;
        parameters.Add("limitFrom", now - DailyLimitWindow);

        Task<int> RunAsync(string sql) => connection.ExecuteAsync(new CommandDefinition(sql, parameters, transaction, cancellationToken: cancellationToken));

        var webhookPayloads = await RunAsync(
            "delete from webhook_payloads where delivery_id in (select id from webhook_deliveries where order_id = any(@orderIds))");
        var snapshots = await RunAsync("delete from checkout_order_snapshots where checkout_session_id = any(@checkoutIds)");

        // The record that a call happened stays, with its masked payloads; what could be revealed goes.
        var calls = await RunAsync(
            """
            update audit_entries set request_sealed = null, response_sealed = null
            where resource_id = any(@resourceIds) and (request_sealed is not null or response_sealed is not null)
            """);

        var signIns = await RunAsync($"delete from oauth_authorization_requests where {SignInFilter}");
        var phoneEvents = await RunAsync("delete from phone_events where phone_hash = any(@phoneHashes)");

        // A charge inside the daily limit's window keeps its customer reference: erasing it would let the same store
        // account spend the limit again today through a new link.
        var unlinked = await RunAsync(
            """
            update checkout_sessions
            set linked_identity_id = null,
                charged_customer_ref = case when completed_at >= @limitFrom then charged_customer_ref else null end
            where id = any(@checkoutIds)
              and (linked_identity_id is not null or (charged_customer_ref is not null and (completed_at is null or completed_at < @limitFrom)))
            """);
        var kept = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "select count(*) from checkout_sessions where id = any(@checkoutIds) and charged_customer_ref is not null",
            parameters, transaction, cancellationToken: cancellationToken));

        // The link's tokens go with it (cascade): the agent can no longer act for the shopper.
        var links = await RunAsync("delete from identity_links where id = any(@linkIds)");

        await transaction.CommitAsync(cancellationToken);
        return new ShopperErasure(links, signIns, phoneEvents, unlinked, snapshots, webhookPayloads, calls, kept);
    }

    private const string SignInFilter = "(phone_hash = any(@phoneHashes) or customer_ref = any(@customerRefs) or link_id = any(@linkIds))";

    private async Task<Found> FindAsync(NpgsqlConnection connection, IDbTransaction? transaction, ShopperSubject subject, CancellationToken cancellationToken)
    {
        HashSet<string> phoneHashes = new(StringComparer.Ordinal);
        HashSet<string> customerRefs = new(StringComparer.Ordinal);
        if (subject.Phone is { } phone)
        {
            phoneHashes.Add(_protector.HashPhone(phone));
        }

        if (subject.CustomerRef is { } customerRef)
        {
            customerRefs.Add(customerRef);
        }

        // Twice: a link found by the phone names a customer, whose other links (another agent, an older phone) are theirs too.
        List<LinkRow> links = [];
        for (var pass = 0; pass < 2; pass++)
        {
            links = (await connection.QueryAsync<LinkRow>(new CommandDefinition(
                """
                select id, customer_ref as customerref, phone_hash as phonehash, masked_phone as maskedphone, sealed_profile as sealedprofile,
                       scopes, locale, linked_at as linkedat, last_used_at as lastusedat, revoked_at as revokedat
                from identity_links where phone_hash = any(@phoneHashes) or customer_ref = any(@customerRefs) order by linked_at
                """,
                new { phoneHashes = phoneHashes.ToArray(), customerRefs = customerRefs.ToArray() }, transaction, cancellationToken: cancellationToken))).AsList();
            phoneHashes.UnionWith(links.Select(l => l.PhoneHash));
            customerRefs.UnionWith(links.Select(l => l.CustomerRef));
        }

        var linkIds = links.Select(l => l.Id).ToArray();
        var parameters = new DynamicParameters();
        parameters.Add("phoneHashes", phoneHashes.ToArray());
        parameters.Add("customerRefs", customerRefs.ToArray());
        parameters.Add("linkIds", linkIds);
        parameters.Add("linkIdTexts", linkIds.Select(id => id.ToString()).ToArray());

        var checkoutIds = (await connection.QueryAsync<string>(new CommandDefinition(
            "select id from checkout_sessions where linked_identity_id = any(@linkIdTexts) or charged_customer_ref = any(@customerRefs)",
            parameters, transaction, cancellationToken: cancellationToken))).ToArray();
        parameters.Add("checkoutIds", checkoutIds);
        var orderIds = (await connection.QueryAsync<Guid>(new CommandDefinition(
            "select id from orders where checkout_session_id = any(@checkoutIds)", parameters, transaction, cancellationToken: cancellationToken))).ToArray();
        parameters.Add("orderIds", orderIds);
        parameters.Add("resourceIds", checkoutIds.Concat(orderIds.Select(id => id.ToString())).ToArray());
        return new Found(links, [.. customerRefs.Order(StringComparer.Ordinal)], parameters);
    }

    private string? Open(string? sealedText, string purpose) => sealedText is null ? null : pii.Open(sealedText, purpose);

    private sealed record Found(IReadOnlyList<LinkRow> Links, IReadOnlyList<string> CustomerRefs, DynamicParameters Parameters);

    private sealed class LinkRow
    {
        public Guid Id { get; init; }

        public string CustomerRef { get; init; } = string.Empty;

        public string PhoneHash { get; init; } = string.Empty;

        public string MaskedPhone { get; init; } = string.Empty;

        public string SealedProfile { get; init; } = string.Empty;

        public string[] Scopes { get; init; } = [];

        public string Locale { get; init; } = string.Empty;

        public DateTimeOffset LinkedAt { get; init; }

        public DateTimeOffset? LastUsedAt { get; init; }

        public DateTimeOffset? RevokedAt { get; init; }
    }

    private sealed class CheckoutRow
    {
        public string Id { get; init; } = string.Empty;

        public string Status { get; init; } = string.Empty;

        public string Currency { get; init; } = string.Empty;

        public long? ChargedAmountMinor { get; init; }

        public string? PlatformOrderRef { get; init; }

        public string AgentProfileUrl { get; init; } = string.Empty;

        public DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset? CompletedAt { get; init; }

        public string? Snapshot { get; init; }
    }

    private sealed class WebhookRow
    {
        public Guid Id { get; init; }

        public Guid OrderId { get; init; }

        public string Url { get; init; } = string.Empty;

        public string Status { get; init; } = string.Empty;

        public DateTimeOffset CreatedAt { get; init; }

        public string? Content { get; init; }
    }

    private sealed class CallRow
    {
        public Guid Id { get; init; }

        public DateTimeOffset OccurredAt { get; init; }

        public string Operation { get; init; } = string.Empty;

        public string? ResourceId { get; init; }

        public int StatusCode { get; init; }

        public string? RequestMasked { get; init; }

        public string? ResponseMasked { get; init; }

        public string? RequestSealed { get; init; }

        public string? ResponseSealed { get; init; }
    }
}
