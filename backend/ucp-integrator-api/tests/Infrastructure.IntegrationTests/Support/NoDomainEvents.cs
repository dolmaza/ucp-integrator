using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Support;

/// <summary>A dispatcher with no subscribers, for tests that save aggregates without the rest of the application.</summary>
internal static class NoDomainEvents
{
    public static DomainEventDispatcher Dispatcher { get; } = new(new ServiceCollection().BuildServiceProvider());
}
