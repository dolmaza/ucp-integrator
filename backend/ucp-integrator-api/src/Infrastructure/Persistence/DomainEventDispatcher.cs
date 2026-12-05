using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.BuildingBlocks.Domain;

namespace UcpIntegrator.Infrastructure.Persistence;

/// <summary>
/// Hands the events of every tracked aggregate to their subscribers before the unit of work commits. A subscriber may
/// change more aggregates, whose events are handed on in turn, so everything one change sets off is saved together.
/// </summary>
internal sealed class DomainEventDispatcher(IServiceProvider services)
{
    private const int MaxRounds = 8;
    private static readonly ConcurrentDictionary<Type, Func<object, IDomainEvent, CancellationToken, Task>> Invokers = new();

    public async Task DispatchAsync(DbContext db, CancellationToken cancellationToken)
    {
        for (var round = 0; round < MaxRounds; round++)
        {
            List<IDomainEvent> events =
            [
                .. db.ChangeTracker.Entries<IHasDomainEvents>().ToList().SelectMany(e => e.Entity.DequeueDomainEvents()),
            ];
            if (events.Count == 0)
            {
                return;
            }

            foreach (var domainEvent in events)
            {
                var subscriberType = typeof(IDomainEventSubscriber<>).MakeGenericType(domainEvent.GetType());
                var invoke = Invokers.GetOrAdd(domainEvent.GetType(), CreateInvoker);
                foreach (var subscriber in services.GetServices(subscriberType))
                {
                    await invoke(subscriber!, domainEvent, cancellationToken);
                }
            }
        }

        throw new InvalidOperationException($"Domain events kept raising more events after {MaxRounds} rounds; a subscriber loops.");
    }

    private static Func<object, IDomainEvent, CancellationToken, Task> CreateInvoker(Type eventType)
    {
        var method = typeof(DomainEventDispatcher).GetMethod(nameof(InvokeAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(eventType);
        return method.CreateDelegate<Func<object, IDomainEvent, CancellationToken, Task>>();
    }

    private static Task InvokeAsync<TEvent>(object subscriber, IDomainEvent domainEvent, CancellationToken cancellationToken)
        where TEvent : IDomainEvent =>
        ((IDomainEventSubscriber<TEvent>)subscriber).HandleAsync((TEvent)domainEvent, cancellationToken);
}
