using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Orders;

internal sealed class OrderRepository(UcpIntegratorDbContext db) : IOrderRepository
{
    public Task<Order?> GetAsync(OrderId id, CancellationToken cancellationToken) =>
        db.Orders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<Order?> FindByPlatformRefAsync(string platformOrderRef, CancellationToken cancellationToken) =>
        db.Orders.Local.FirstOrDefault(o => o.PlatformOrderRef == platformOrderRef)
        ?? await db.Orders.FirstOrDefaultAsync(o => o.PlatformOrderRef == platformOrderRef, cancellationToken);

    public void Add(Order order) => db.Orders.Add(order);

    public void Remove(Order order) => db.Orders.Remove(order);
}
