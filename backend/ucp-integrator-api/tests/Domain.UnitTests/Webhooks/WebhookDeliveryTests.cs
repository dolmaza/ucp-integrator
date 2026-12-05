using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.UnitTests.Orders;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Domain.UnitTests.Webhooks;

public sealed class WebhookDeliveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, 750, TimeSpan.Zero);
    private static readonly TimeSpan Claim = TimeSpan.FromSeconds(30);
    private static readonly WebhookRetryPolicy TwoRetries = new([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5)]);

    private static WebhookDelivery Scheduled() =>
        WebhookDelivery.Schedule(Order.Place(OrderTests.Completed()), "https://agent.example/webhooks/orders", Now, Claim);

    [Fact]
    public void Schedule_HoldsTheFirstAttemptForItsCreator_AndKeepsWholeSeconds()
    {
        var delivery = Scheduled();

        delivery.Status.Should().Be(WebhookDeliveryStatus.Pending);
        delivery.OrderRevision.Should().Be(1);
        delivery.NextAttemptAt.Should().Be(Now + Claim);
        delivery.OccurredAt.Should().Be(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Succeeded_DeliversIt()
    {
        var delivery = Scheduled();

        delivery.Succeeded(204, Now);

        delivery.Status.Should().Be(WebhookDeliveryStatus.Delivered);
        delivery.Attempts.Should().Be(1);
        delivery.DeliveredAt.Should().Be(Now);
        delivery.NextAttemptAt.Should().BeNull();
    }

    [Fact]
    public void Failed_SchedulesRetriesByThePolicy_ThenDeadLetters()
    {
        var delivery = Scheduled();

        delivery.Failed(500, "HTTP 500", TwoRetries, Now);
        delivery.NextAttemptAt.Should().Be(Now.AddSeconds(1));
        delivery.Failed(null, "unreachable", TwoRetries, Now.AddSeconds(1));
        delivery.NextAttemptAt.Should().Be(Now.AddSeconds(6));
        delivery.Status.Should().Be(WebhookDeliveryStatus.Pending);

        delivery.Failed(503, "HTTP 503", TwoRetries, Now.AddSeconds(6));

        delivery.Status.Should().Be(WebhookDeliveryStatus.DeadLettered);
        delivery.Attempts.Should().Be(3);
        delivery.NextAttemptAt.Should().BeNull();
        delivery.LastStatusCode.Should().Be(503);
    }

    [Fact]
    public void Failed_TruncatesALongError()
    {
        var delivery = Scheduled();

        delivery.Failed(null, new string('x', 2000), TwoRetries, Now);

        delivery.LastError.Should().HaveLength(WebhookDelivery.MaxErrorLength);
    }

    [Fact]
    public void Replay_OnlyADeadLetter_AndAsTheSameEvent()
    {
        var delivery = Scheduled();
        delivery.Replay(Now).Error.Should().Be(WebhookErrors.NotDeadLettered);
        foreach (var _ in Enumerable.Range(0, TwoRetries.MaxAttempts))
        {
            delivery.Failed(500, "HTTP 500", TwoRetries, Now);
        }

        delivery.Replay(Now.AddHours(1)).IsSuccess.Should().BeTrue();

        delivery.Status.Should().Be(WebhookDeliveryStatus.Pending);
        delivery.Attempts.Should().Be(0);
        delivery.NextAttemptAt.Should().Be(Now.AddHours(1));
        delivery.OccurredAt.Should().Be(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void DefaultPolicy_BacksOffForAboutADay()
    {
        var policy = WebhookRetryPolicy.Default;

        policy.DelayAfter(1).Should().Be(TimeSpan.FromSeconds(1));
        policy.DelayAfter(policy.MaxAttempts).Should().BeNull();
        policy.Delays.Aggregate(TimeSpan.Zero, (sum, d) => sum + d).Should().BeCloseTo(TimeSpan.FromHours(22), TimeSpan.FromHours(1));
    }
}
