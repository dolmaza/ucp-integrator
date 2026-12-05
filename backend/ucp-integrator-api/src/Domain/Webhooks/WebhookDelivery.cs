using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Orders;

namespace UcpIntegrator.Domain.Webhooks;

/// <summary>
/// One order event on its way to the agent platform's webhook: the same event, with the same id, timestamp and body,
/// until it is acknowledged or its retries run out and it is dead-lettered (order.md, Order Event Webhook).
/// </summary>
public sealed class WebhookDelivery : AggregateRoot<WebhookDeliveryId>
{
    public const int MaxErrorLength = 512;

    private WebhookDelivery(OrderId orderId, int orderRevision, string platformOrderRef, string agentProfileUrl, string url, DateTimeOffset now, TimeSpan claim)
        : base(WebhookDeliveryId.New())
    {
        OrderId = orderId;
        OrderRevision = orderRevision;
        PlatformOrderRef = platformOrderRef;
        AgentProfileUrl = agentProfileUrl;
        Url = url;
        Status = WebhookDeliveryStatus.Pending;
        OccurredAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        NextAttemptAt = now + claim;
        CreatedAt = now;
        UpdatedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private WebhookDelivery()
        : base(default)
    {
        PlatformOrderRef = string.Empty;
        AgentProfileUrl = string.Empty;
        Url = string.Empty;
    }

    public OrderId OrderId { get; }

    /// <summary>The order's revision this event reports; one event per revision.</summary>
    public int OrderRevision { get; }

    public string PlatformOrderRef { get; }

    public string AgentProfileUrl { get; }

    /// <summary>The <c>webhook_url</c> the agent's profile declared for the order capability when the event happened.</summary>
    public string Url { get; }

    /// <summary>The event's time, whole seconds: the <c>Webhook-Timestamp</c> of every attempt.</summary>
    public DateTimeOffset OccurredAt { get; }

    public WebhookDeliveryStatus Status { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }

    public DateTimeOffset? LastAttemptAt { get; private set; }

    /// <summary>The HTTP status the endpoint last answered, absent when it could not be reached.</summary>
    public int? LastStatusCode { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public int Revision { get; private set; } = 1;

    /// <summary>
    /// A new event for the order as it is now. Its first attempt belongs to the caller, which makes it at once; the
    /// delivery is held from other workers for <paramref name="claim"/>, after which they retry it if that attempt died.
    /// </summary>
    public static WebhookDelivery Schedule(Order order, string url, DateTimeOffset now, TimeSpan claim) =>
        new(order.Id, order.Revision, order.PlatformOrderRef, order.AgentProfileUrl, url, now, claim);

    /// <summary>The endpoint acknowledged the event with a 2xx.</summary>
    public void Succeeded(int statusCode, DateTimeOffset now)
    {
        Attempts++;
        Status = WebhookDeliveryStatus.Delivered;
        LastStatusCode = statusCode;
        LastError = null;
        LastAttemptAt = now;
        DeliveredAt = now;
        NextAttemptAt = null;
        Touch(now);
    }

    /// <summary>The attempt failed; the next is scheduled by the policy, or the delivery is dead-lettered.</summary>
    public void Failed(int? statusCode, string error, WebhookRetryPolicy policy, DateTimeOffset now)
    {
        Attempts++;
        LastStatusCode = statusCode;
        LastError = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        LastAttemptAt = now;
        if (policy.DelayAfter(Attempts) is { } delay)
        {
            NextAttemptAt = now + delay;
        }
        else
        {
            Status = WebhookDeliveryStatus.DeadLettered;
            NextAttemptAt = null;
        }

        Touch(now);
    }

    /// <summary>Sends a dead-lettered event again, as the same event, with a fresh round of retries.</summary>
    public Result Replay(DateTimeOffset now)
    {
        if (Status != WebhookDeliveryStatus.DeadLettered)
        {
            return Result.Failure(WebhookErrors.NotDeadLettered);
        }

        Status = WebhookDeliveryStatus.Pending;
        Attempts = 0;
        NextAttemptAt = now;
        Touch(now);
        return Result.Success();
    }

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Revision++;
    }
}
