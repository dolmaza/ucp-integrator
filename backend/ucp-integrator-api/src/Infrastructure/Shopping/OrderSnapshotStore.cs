using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.Shopping;

internal sealed class OrderSnapshotStore(UcpIntegratorDbContext db, PiiProtector protector, TimeProvider clock) : IOrderSnapshotStore
{
    private const string Purpose = "checkout_order_snapshots.content";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Add(CheckoutSessionId id, OrderSnapshot snapshot) =>
        db.OrderSnapshots.Add(new StoredOrderSnapshot
        {
            CheckoutSessionId = id,
            Content = protector.Seal(JsonSerializer.Serialize(snapshot, Json), Purpose),
            CreatedAt = clock.GetUtcNow(),
        });

    public async Task<OrderSnapshot?> GetAsync(CheckoutSessionId id, CancellationToken cancellationToken)
    {
        var stored = db.OrderSnapshots.Local.FirstOrDefault(s => s.CheckoutSessionId == id)
                     ?? await db.OrderSnapshots.AsNoTracking().FirstOrDefaultAsync(s => s.CheckoutSessionId == id, cancellationToken);
        return stored is not null && protector.Open(stored.Content, Purpose) is { } json
            ? JsonSerializer.Deserialize<OrderSnapshot>(json, Json)
            : null;
    }
}

/// <summary>A row of <c>checkout_order_snapshots</c>; one per checkout that placed an order, deleted with it.</summary>
internal sealed class StoredOrderSnapshot
{
    public required CheckoutSessionId CheckoutSessionId { get; init; }

    public required string Content { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}
