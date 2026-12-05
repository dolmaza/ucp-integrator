namespace UcpIntegrator.Domain.Orders;

public interface IOrderRepository
{
    Task<Order?> GetAsync(OrderId id, CancellationToken cancellationToken);

    Task<Order?> FindByPlatformRefAsync(string platformOrderRef, CancellationToken cancellationToken);

    void Add(Order order);

    void Remove(Order order);
}
