using Dapper;
using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Orders;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.Orders.Events;
using UcpIntegrator.Domain.Webhooks;
using UcpIntegrator.Infrastructure.Messaging;
using UcpIntegrator.Infrastructure.Orders;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.Shopping;
using UcpIntegrator.Infrastructure.Webhooks;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Orders;

[Collection(PostgresTestGroup.Name)]
public sealed class OrderPersistenceTests(PostgresDatabase database) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    public Task InitializeAsync() => database.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task CompletingACheckout_SavesItsOrderAndTheOutboxMessage_InTheSameTransaction()
    {
        await using var db = database.CreateDb();
        var session = Completable("2001");
        new CheckoutSessionRepository(db).Add(session);

        session.Complete(PaymentPath.CashOnDelivery, "cash_on_delivery", 3950, null, Now).IsSuccess.Should().BeTrue();
        (await UnitOfWork(db).SaveChangesAsync(CheckoutErrors.ChangedConcurrently, default)).IsSuccess.Should().BeTrue();

        await using var read = database.CreateDb();
        var order = await new OrderRepository(read).FindByPlatformRefAsync("2001", default);
        order!.CheckoutSessionId.Should().Be(session.Id);
        order.Revision.Should().Be(1);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var messages = (await connection.QueryAsync<(string Type, string Payload)>(
            "select type, payload::text from outbox_messages where published_at is null")).ToList();
        messages.Should().ContainSingle().Which.Type.Should().Be("order.changed");
        messages[0].Payload.Should().Contain(order.Id.Value.ToString()).And.Contain("\"revision\": 1");
    }

    [Fact]
    public async Task ARefFromAnotherCheckout_ReplacesTheStaleOrder()
    {
        await using (var db = database.CreateDb())
        {
            var first = Completable("2002");
            new CheckoutSessionRepository(db).Add(first);
            first.Complete(PaymentPath.CashOnDelivery, "cash_on_delivery", 3950, null, Now);
            await UnitOfWork(db).SaveChangesAsync(CheckoutErrors.ChangedConcurrently, default);
        }

        var second = Completable("2002");
        await using (var db = database.CreateDb())
        {
            new CheckoutSessionRepository(db).Add(second);
            second.Complete(PaymentPath.CashOnDelivery, "cash_on_delivery", 3950, null, Now.AddHours(1));
            (await UnitOfWork(db).SaveChangesAsync(CheckoutErrors.ChangedConcurrently, default)).IsSuccess.Should().BeTrue();
        }

        await using var read = database.CreateDb();
        (await new OrderRepository(read).FindByPlatformRefAsync("2002", default))!.CheckoutSessionId.Should().Be(second.Id);
    }

    [Fact]
    public async Task AnOrder_KeepsItsShipment()
    {
        var order = Order.Place(new CheckoutCompleted(CheckoutSessionId.New(), "2003", "https://agent.example/p", "GEL", 100, null, null, Now));
        order.Observe(OrderState.Shipped, new Shipment("DHL", "TRK1", "https://tracking.example/TRK1"), Now.AddHours(1));
        await using (var db = database.CreateDb())
        {
            new OrderRepository(db).Add(order);
            await db.SaveChangesAsync();
        }

        await using var read = database.CreateDb();
        var found = await new OrderRepository(read).GetAsync(order.Id, default);
        found!.State.Should().Be(OrderState.Shipped);
        found.Shipment.Should().Be(new Shipment("DHL", "TRK1", "https://tracking.example/TRK1"));
        found.ShippedAt.Should().Be(Now.AddHours(1));
        found.Revision.Should().Be(2);
    }

    [Fact]
    public async Task ClaimDue_TakesOnlyDueDeliveries_AndHoldsThemForTheLease()
    {
        var order = Order.Place(new CheckoutCompleted(CheckoutSessionId.New(), "2004", "https://agent.example/p", "GEL", 100, null, null, Now));
        var due = WebhookDelivery.Schedule(order, "https://agent.example/hooks", Now, TimeSpan.Zero);
        var claimedByItsCreator = WebhookDelivery.Schedule(order, "https://agent.example/hooks", Now, TimeSpan.FromSeconds(30));
        var delivered = WebhookDelivery.Schedule(order, "https://agent.example/hooks", Now, TimeSpan.Zero);
        delivered.Succeeded(200, Now);
        await using (var db = database.CreateDb())
        {
            db.Orders.Add(order);
            // One event per revision is the rule; these stand for three revisions of the same order.
            db.Entry(claimedByItsCreator).Property(d => d.OrderRevision).CurrentValue = 2;
            db.Entry(delivered).Property(d => d.OrderRevision).CurrentValue = 3;
            db.WebhookDeliveries.AddRange(due, claimedByItsCreator, delivered);
            await db.SaveChangesAsync();
        }

        await using var claimer = database.CreateDb();
        var repository = new WebhookDeliveryRepository(claimer, database.DataSource);

        (await repository.ClaimDueAsync(Now.AddSeconds(1), TimeSpan.FromSeconds(30), 10, default)).Should().Equal(due.Id);
        (await repository.ClaimDueAsync(Now.AddSeconds(2), TimeSpan.FromSeconds(30), 10, default)).Should().BeEmpty();
        (await repository.ClaimDueAsync(Now.AddSeconds(31), TimeSpan.FromSeconds(30), 10, default))
            .Should().BeEquivalentTo([due.Id, claimedByItsCreator.Id]);
    }

    private static CheckoutSession Completable(string orderRef)
    {
        var session = CheckoutSession.Start("cart-" + orderRef, "GEL", "https://agent.example/p", null, Now, TimeSpan.FromHours(6));
        session.Assess(CheckoutStatus.ReadyForComplete, Now);
        session.BeginCompletion(Now);
        session.RecordOrder(orderRef, "GE-" + orderRef, null, Now);
        return session;
    }

    private static UnitOfWork UnitOfWork(UcpIntegratorDbContext db)
    {
        var services = new ServiceCollection()
            .AddSingleton(db)
            .AddSingleton(TimeProvider.System)
            .AddScoped<IOrderRepository, OrderRepository>()
            .AddScoped<IOutbox, Outbox>()
            .AddScoped<IDomainEventSubscriber<CheckoutCompleted>, PlaceOrderOnCheckoutCompleted>()
            .AddScoped<IDomainEventSubscriber<OrderCreated>, PublishOrderChanges>()
            .AddScoped<IDomainEventSubscriber<OrderUpdated>, PublishOrderChanges>()
            .BuildServiceProvider();
        return new UnitOfWork(db, new DomainEventDispatcher(services));
    }
}
