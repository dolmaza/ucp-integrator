using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Carts;

namespace UcpIntegrator.Domain.Checkout;

/// <summary>
/// The thin checkout record of ADR-0003: it links the agent's checkout id to the platform cart and keeps only the
/// protocol state the platform cannot hold. Prices, lines and stock are re-read from the platform on every call.
/// </summary>
public sealed class CheckoutSession : AggregateRoot<CheckoutSessionId>
{
    private CheckoutSession(
        CheckoutSessionId id, string platformCartRef, string currency, string agentProfileUrl, CartSessionId? cartId, DateTimeOffset now, TimeSpan lifetime)
        : base(id)
    {
        PlatformCartRef = platformCartRef;
        Currency = currency;
        AgentProfileUrl = agentProfileUrl;
        CartId = cartId;
        OpenCartId = cartId;
        Status = CheckoutStatus.Incomplete;
        CreatedAt = now;
        UpdatedAt = now;
        ExpiresAt = now + lifetime;
    }

    /// <summary>For EF Core materialization.</summary>
    private CheckoutSession()
        : base(default)
    {
        PlatformCartRef = string.Empty;
        Currency = string.Empty;
        AgentProfileUrl = string.Empty;
    }

    public string PlatformCartRef { get; }

    public string Currency { get; }

    /// <summary>The profile of the agent platform that opened the session; only it may act on the session.</summary>
    public string AgentProfileUrl { get; }

    /// <summary>The cart this checkout was converted from, if any.</summary>
    public CartSessionId? CartId { get; }

    /// <summary>
    /// <see cref="CartId"/> while the session is open, cleared once it ends. Unique in storage, so a cart has at most
    /// one open checkout even when two conversions race (cart/index.md, Idempotent conversion).
    /// </summary>
    public CartSessionId? OpenCartId { get; private set; }

    public CheckoutStatus Status { get; private set; }

    public FulfillmentMethodType FulfillmentMethod { get; private set; } = FulfillmentMethodType.Shipping;

    /// <summary>The id the shipping destination goes by: the agent's own when it named one, else <see cref="DefaultShippingDestinationId"/>.</summary>
    public string ShippingDestinationId { get; private set; } = DefaultShippingDestinationId;

    public int Revision { get; private set; } = 1;

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? CanceledAt { get; private set; }

    public const string DefaultShippingDestinationId = "dest_1";

    public const int MaxDestinationIdLength = 64;

    public bool IsTerminal => Status is CheckoutStatus.Completed or CheckoutStatus.Canceled;

    public static CheckoutSession Start(
        string platformCartRef, string currency, string agentProfileUrl, CartSessionId? cartId, DateTimeOffset now, TimeSpan lifetime) =>
        new(CheckoutSessionId.New(), platformCartRef, currency, agentProfileUrl, cartId, now, lifetime);

    public bool BelongsTo(string agentProfileUrl) => string.Equals(AgentProfileUrl, agentProfileUrl, StringComparison.Ordinal);

    /// <summary>An expired session is canceled (checkout/index.md: <c>canceled</c> means invalid or expired).</summary>
    public bool ExpireIfDue(DateTimeOffset now)
    {
        if (IsTerminal || now < ExpiresAt)
        {
            return false;
        }

        Status = CheckoutStatus.Canceled;
        CanceledAt = ExpiresAt;
        Touch(now);
        return true;
    }

    /// <summary>Whether the agent may still change the session; the reason it may not otherwise.</summary>
    public Result EnsureUpdatable() => Status switch
    {
        CheckoutStatus.Canceled => Result.Failure(CheckoutErrors.AlreadyCanceled),
        CheckoutStatus.Completed => Result.Failure(CheckoutErrors.AlreadyCompleted),
        CheckoutStatus.CompleteInProgress => Result.Failure(CheckoutErrors.CompleteInProgress),
        _ => Result.Success(),
    };

    public Result ChooseFulfillmentMethod(FulfillmentMethodType method, DateTimeOffset now)
    {
        var updatable = EnsureUpdatable();
        if (updatable.IsFailure)
        {
            return updatable;
        }

        if (FulfillmentMethod != method)
        {
            FulfillmentMethod = method;
            Touch(now);
        }

        return Result.Success();
    }

    /// <summary>Keeps the id the agent gave the shipping destination, so it reads back under the same name.</summary>
    public Result NameShippingDestination(string? id, DateTimeOffset now)
    {
        var updatable = EnsureUpdatable();
        if (updatable.IsFailure)
        {
            return updatable;
        }

        var name = string.IsNullOrWhiteSpace(id) ? DefaultShippingDestinationId : id.Trim();
        if (name.Length > MaxDestinationIdLength)
        {
            return Result.Failure(CheckoutErrors.DestinationIdTooLong);
        }

        if (!string.Equals(name, ShippingDestinationId, StringComparison.Ordinal))
        {
            ShippingDestinationId = name;
            Touch(now);
        }

        return Result.Success();
    }

    /// <summary>Records the status derived from the platform cart as it was just read.</summary>
    public Result Assess(CheckoutStatus status, DateTimeOffset now)
    {
        if (status is not (CheckoutStatus.Incomplete or CheckoutStatus.RequiresEscalation or CheckoutStatus.ReadyForComplete))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Only an open session's readiness is assessed.");
        }

        var updatable = EnsureUpdatable();
        if (updatable.IsFailure)
        {
            return updatable;
        }

        if (Status != status)
        {
            Status = status;
            Touch(now);
        }

        return Result.Success();
    }

    /// <summary>Cancels the session. Canceling again is a no-op, so a retried cancel gets the same answer.</summary>
    public Result Cancel(DateTimeOffset now)
    {
        switch (Status)
        {
            case CheckoutStatus.Canceled:
                return Result.Success();
            case CheckoutStatus.Completed:
                return Result.Failure(CheckoutErrors.AlreadyCompleted);
            default:
                Status = CheckoutStatus.Canceled;
                CanceledAt = now;
                Touch(now);
                return Result.Success();
        }
    }

    private void Touch(DateTimeOffset now)
    {
        OpenCartId = IsTerminal ? null : CartId;
        UpdatedAt = now;
        Revision++;
    }
}
