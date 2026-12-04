using UcpIntegrator.BuildingBlocks.Domain;

namespace UcpIntegrator.Domain.UnitTests.BuildingBlocks;

public sealed class AggregateRootTests
{
    private sealed record SampleEvent(DateTimeOffset OccurredAt) : IDomainEvent;

    private sealed class SampleAggregate(Guid id) : AggregateRoot<Guid>(id)
    {
        public void DoSomething() => Raise(new SampleEvent(DateTimeOffset.UnixEpoch));
    }

    private sealed class OtherAggregate(Guid id) : AggregateRoot<Guid>(id);

    [Fact]
    public void DequeueDomainEvents_ReturnsRaisedEventsAndClears()
    {
        var aggregate = new SampleAggregate(Guid.NewGuid());
        aggregate.DoSomething();

        var events = aggregate.DequeueDomainEvents();

        events.Should().ContainSingle().Which.Should().BeOfType<SampleEvent>();
        aggregate.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Entities_WithSameTypeAndId_AreEqual()
    {
        var id = Guid.NewGuid();

        (new SampleAggregate(id) == new SampleAggregate(id)).Should().BeTrue();
    }

    [Fact]
    public void Entities_OfDifferentTypes_WithSameId_AreNotEqual()
    {
        var id = Guid.NewGuid();

        new SampleAggregate(id).Equals(new OtherAggregate(id)).Should().BeFalse();
    }
}
