using Dapper;
using UcpIntegrator.Application.Abstractions.Privacy;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Infrastructure.Linking;
using UcpIntegrator.Infrastructure.Monitoring;
using UcpIntegrator.Infrastructure.Privacy;
using UcpIntegrator.Infrastructure.Security.Pii;
using UcpIntegrator.Infrastructure.Shopping;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Security;

/// <summary>A shopper's access and erasure requests (security review L8).</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class ShopperDataTests(PostgresDatabase database) : IAsyncLifetime
{
    private const string Phone = "+995555123456";
    private const string OtherPhone = "+995555000444";

    private readonly PiiProtector _pii = TestPii.Create();

    public Task InitializeAsync() => database.ResetAsync();

    public async Task DisposeAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "delete from audit_entries; delete from phone_events; delete from checkout_sessions; delete from identity_links");
    }

    [Fact]
    public async Task AnExport_HoldsEverythingForTheShopper_Unsealed_AndNothingOfAnyoneElse()
    {
        var mine = await SeedShopperAsync(Phone, "cust_1", "chk_mine", DateTimeOffset.UtcNow.AddDays(-3));
        await SeedShopperAsync(OtherPhone, "cust_2", "chk_theirs", DateTimeOffset.UtcNow.AddDays(-3));
        var shoppers = new ShopperData(database.DataSource, _pii);

        var byPhone = await shoppers.ExportAsync(new ShopperSubject(Phone, null), CancellationToken.None);
        var byRef = await shoppers.ExportAsync(new ShopperSubject(null, "cust_1"), CancellationToken.None);

        foreach (var export in new[] { byPhone, byRef })
        {
            export.CustomerRefs.Should().Equal("cust_1");
            var link = export.Links.Should().ContainSingle().Subject;
            link.Id.Should().Be(mine);
            link.Phone.Should().Be(Phone);
            link.Email.Should().Be("cust_1@example.ge");
            var checkout = export.Checkouts.Should().ContainSingle().Subject;
            checkout.Id.Should().Be("chk_mine");
            checkout.OrderSnapshot.Should().Contain("12 Rustaveli Ave");
            var call = export.Calls.Should().ContainSingle().Subject;
            call.Request.Should().Contain("cust_1@example.ge", "the sealed payload is opened, not the masked one");
        }

        (await shoppers.ExportAsync(new ShopperSubject("+995555999999", null), CancellationToken.None)).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task AnErasure_RemovesTheShoppersData_KeepsTheRecordOfTheCall_AndLeavesOthersAlone()
    {
        await SeedShopperAsync(Phone, "cust_1", "chk_mine", DateTimeOffset.UtcNow.AddDays(-3));
        await SeedShopperAsync(OtherPhone, "cust_2", "chk_theirs", DateTimeOffset.UtcNow.AddDays(-3));
        var shoppers = new ShopperData(database.DataSource, _pii);

        var erased = await shoppers.EraseAsync(new ShopperSubject(Phone, null), DateTimeOffset.UtcNow, CancellationToken.None);

        erased.Should().BeEquivalentTo(new
        {
            Links = 1, PhoneEvents = 1, CheckoutsUnlinked = 1, OrderSnapshots = 1, CallPayloads = 1, ChargesKeptForTheDailyLimit = 0,
        });
        var after = await shoppers.ExportAsync(new ShopperSubject(Phone, "cust_1"), CancellationToken.None);
        after.IsEmpty.Should().BeTrue();

        await using var connection = await database.DataSource.OpenConnectionAsync();
        (await connection.QuerySingleAsync<(string? Link, string? Customer)>(
            "select linked_identity_id, charged_customer_ref from checkout_sessions where id = 'chk_mine'")).Should().Be((null, null));
        var call = await connection.QuerySingleAsync<(string? Sealed, string Masked)>(
            "select request_sealed, request_masked from audit_entries where resource_id = 'chk_mine'");
        call.Sealed.Should().BeNull();
        call.Masked.Should().NotBeNullOrEmpty("the masked record of the call stays");

        var theirs = await shoppers.ExportAsync(new ShopperSubject(OtherPhone, null), CancellationToken.None);
        theirs.Links.Should().ContainSingle();
        theirs.Checkouts.Single().OrderSnapshot.Should().NotBeNull();
        theirs.Calls.Single().Request.Should().Contain("cust_2@example.ge");
        (await shoppers.EraseAsync(new ShopperSubject(Phone, null), DateTimeOffset.UtcNow, CancellationToken.None)).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task AChargeFromToday_KeepsItsCustomer_SoTheDailyLimitHolds()
    {
        await SeedShopperAsync(Phone, "cust_1", "chk_today", DateTimeOffset.UtcNow.AddHours(-2));
        var shoppers = new ShopperData(database.DataSource, _pii);

        var erased = await shoppers.EraseAsync(new ShopperSubject(null, "cust_1"), DateTimeOffset.UtcNow, CancellationToken.None);

        erased.Links.Should().Be(1);
        erased.ChargesKeptForTheDailyLimit.Should().Be(1);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        (await connection.QuerySingleAsync<(string? Link, string? Customer)>(
            "select linked_identity_id, charged_customer_ref from checkout_sessions where id = 'chk_today'")).Should().Be((null, "cust_1"));

        // A day later the same request clears it.
        var later = await shoppers.EraseAsync(new ShopperSubject(null, "cust_1"), DateTimeOffset.UtcNow.AddDays(1), CancellationToken.None);
        later.ChargesKeptForTheDailyLimit.Should().Be(0);
        later.CheckoutsUnlinked.Should().Be(1);
    }

    private async Task<Guid> SeedShopperAsync(string phone, string customerRef, string checkoutId, DateTimeOffset completedAt)
    {
        var protector = new LinkingProtector(_pii);
        var linkId = Guid.NewGuid();
        var email = $"{customerRef}@example.ge";
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        // The link's agent and client do not matter here; skip the foreign keys for these inserts.
        await connection.ExecuteAsync("set local session_replication_role = replica", transaction: transaction);
        await connection.ExecuteAsync(
            """
            insert into identity_links (id, agent_id, client_id, created_at, customer_ref, linked_at, locale, masked_phone, phone_hash, revision, sealed_profile, scopes)
            values (@linkId, @other, @other, now(), @customerRef, now(), 'en', '+995 *** ** 56', @hash, 1, @profile, '{}')
            """,
            new { linkId, other = Guid.NewGuid(), customerRef, hash = protector.HashPhone(phone), profile = protector.Seal(new LinkedProfile(phone, "Nino", email)) },
            transaction);
        await connection.ExecuteAsync(
            """
            insert into checkout_sessions (id, platform_cart_ref, currency, agent_profile_url, status, fulfillment_method, shipping_destination_id,
                                           revision, created_at, updated_at, expires_at, completed_at, linked_identity_id, charged_customer_ref, charged_amount_minor)
            values (@checkoutId, 'cart', 'GEL', 'https://a.example/ucp', 'Completed', 'Shipping', 'dest_1', 1, @completedAt, @completedAt, @completedAt,
                    @completedAt, @link, @customerRef, 3450)
            """,
            new { checkoutId, completedAt, link = linkId.ToString(), customerRef },
            transaction);
        await connection.ExecuteAsync(
            "insert into checkout_order_snapshots (checkout_session_id, content, created_at) values (@checkoutId, @content, now())",
            new { checkoutId, content = _pii.Seal("""{"address":"12 Rustaveli Ave"}""", OrderSnapshotStore.Purpose) },
            transaction);
        await connection.ExecuteAsync(
            """
            insert into audit_entries (id, agent_profile_url, buyer_linked, capability, duration_ms, occurred_at, operation, outcome, request_id,
                                       request_masked, request_sealed, resource_id, status_code, transport, truncated)
            values (@id, 'https://a.example/ucp', true, 'dev.ucp.shopping.checkout', 12, now(), 'complete_checkout', 'success', @requestId,
                    '{"buyer":{"email":"c***@example.ge"}}', @sealedRequest, @checkoutId, 200, 'rest', false)
            """,
            new
            {
                id = Guid.NewGuid(), requestId = Guid.NewGuid().ToString("N"), checkoutId,
                sealedRequest = _pii.Seal("{\"buyer\":{\"email\":\"" + email + "\"}}", AuditLogWriter.RequestPurpose),
            },
            transaction);
        await connection.ExecuteAsync(
            "insert into phone_events (id, at, kind, phone_hash) values (@id, now(), 'CodeSent', @hash)",
            new { id = Guid.NewGuid(), hash = protector.HashPhone(phone) },
            transaction);
        await transaction.CommitAsync();
        return linkId;
    }
}
