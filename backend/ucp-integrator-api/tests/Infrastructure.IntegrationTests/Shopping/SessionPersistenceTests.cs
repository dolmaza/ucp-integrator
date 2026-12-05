using UcpIntegrator.Infrastructure.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Shipping;
using UcpIntegrator.Domain.Store;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.ReadServices;
using UcpIntegrator.Infrastructure.Shopping;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Shopping;

[Collection(PostgresTestGroup.Name)]
public sealed class SessionPersistenceTests(PostgresDatabase database)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CheckoutConvertedFromACart_IsFoundWhileOpen()
    {
        var cart = CartSession.Start("cart-ref", "GEL", "https://agent.example/p", Now, TimeSpan.FromDays(1));
        var checkout = CheckoutSession.Start("cart-ref", "GEL", "https://agent.example/p", cart.Id, Now, TimeSpan.FromHours(6));
        await using (var db = database.CreateDb())
        {
            new CartSessionRepository(db).Add(cart);
            new CheckoutSessionRepository(db).Add(checkout);
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateDb())
        {
            var found = await new CheckoutSessionRepository(db).FindOpenForCartAsync(cart.Id, default);
            found!.Id.Should().Be(checkout.Id);
            found.CreatedAt.Should().Be(Now);
            found.Cancel(Now);
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateDb())
        {
            (await new CheckoutSessionRepository(db).FindOpenForCartAsync(cart.Id, default)).Should().BeNull();
            (await new CartSessionRepository(db).GetAsync(cart.Id, default))!.PlatformCartRef.Should().Be("cart-ref");
        }
    }

    [Fact]
    public async Task ACart_HasAtMostOneOpenCheckout_EvenWhenConversionsRace()
    {
        var cart = CartSession.Start("cart-race", "GEL", "https://agent.example/p", Now, TimeSpan.FromDays(1));
        await using (var db = database.CreateDb())
        {
            new CartSessionRepository(db).Add(cart);
            await db.SaveChangesAsync();
        }

        await using var first = database.CreateDb();
        await using var second = database.CreateDb();
        var winner = CheckoutSession.Start("cart-race", "GEL", "https://agent.example/p", cart.Id, Now, TimeSpan.FromHours(6));
        new CheckoutSessionRepository(first).Add(winner);
        new CheckoutSessionRepository(second).Add(
            CheckoutSession.Start("cart-race", "GEL", "https://agent.example/p", cart.Id, Now, TimeSpan.FromHours(6)));
        await first.SaveChangesAsync();

        (await new UnitOfWork(second, NoDomainEvents.Dispatcher).SaveChangesAsync(CheckoutErrors.ChangedConcurrently, default)).Error
            .Should().Be(CheckoutErrors.ChangedConcurrently);

        await using var after = database.CreateDb();
        var open = await new CheckoutSessionRepository(after).FindOpenForCartAsync(cart.Id, default);
        open!.Id.Should().Be(winner.Id);

        // Once that checkout ends, the cart can be converted again.
        open.Cancel(Now);
        new CheckoutSessionRepository(after).Add(
            CheckoutSession.Start("cart-race", "GEL", "https://agent.example/p", cart.Id, Now, TimeSpan.FromHours(6)));
        await after.SaveChangesAsync();
    }

    [Fact]
    public async Task ConcurrentChanges_ToOneSession_Conflict()
    {
        var checkout = CheckoutSession.Start("cart-ref", "GEL", "https://agent.example/p", null, Now, TimeSpan.FromHours(6));
        await using (var db = database.CreateDb())
        {
            new CheckoutSessionRepository(db).Add(checkout);
            await db.SaveChangesAsync();
        }

        await using var first = database.CreateDb();
        await using var second = database.CreateDb();
        (await new CheckoutSessionRepository(first).GetAsync(checkout.Id, default))!.Assess(CheckoutStatus.ReadyForComplete, Now);
        (await new CheckoutSessionRepository(second).GetAsync(checkout.Id, default))!.Cancel(Now);
        await first.SaveChangesAsync();

        await FluentActions.Awaiting(() => second.SaveChangesAsync()).Should().ThrowAsync<DbUpdateConcurrencyException>();
    }

    [Fact]
    public async Task Settings_AreReadBackByTheReadService()
    {
        await using (var db = database.CreateDb())
        {
            await db.Database.ExecuteSqlRawAsync("delete from store_settings; delete from shipping_rule_sets;");
            new StoreSettingsRepository(db).Add(StoreSettings.Create(
                new StoreProfile("Supra", "GEL", "https://supra.ge"), new BuyerFieldRequirements(ContactRequirement.Phone, District: true), Now).Value);
            new ShippingRuleSetRepository(db).Add(ShippingRuleSet.Create(
                "GEL", [new ShippingRate("tbilisi", "Tbilisi", ShippingRateKind.Delivery, 500, ["Tbilisi"], 10000)], Now).Value);
            await db.SaveChangesAsync();
        }

        var reader = new SettingsReadService(database.DataSource);
        var store = await reader.GetStoreSettingsAsync(default);
        var rules = await reader.GetShippingRulesAsync(default);

        store!.Name.Should().Be("Supra");
        store.BuyerFields.Contact.Should().Be(ContactRequirement.Phone);
        store.BuyerFields.District.Should().BeTrue();
        rules!.Rates.Should().ContainSingle().Which.FreeFromMinor.Should().Be(10000);

        await using var check = database.CreateDb();
        (await new ShippingRuleSetRepository(check).GetAsync(default))!.Rates.Single().Areas.Should().Equal("Tbilisi");
    }
}
