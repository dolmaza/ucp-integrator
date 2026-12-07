using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Connectors.Definitions;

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

    /// <summary>The platform's pending order, once Complete Checkout placed it (ADR-0005). From then on the cart is gone.</summary>
    public string? PlatformOrderRef { get; private set; }

    /// <summary>The order's human-readable number on the platform, e.g. <c>GE-1042</c>.</summary>
    public string? OrderLabel { get; private set; }

    /// <summary>Where the buyer sees the order on the store's site.</summary>
    public string? OrderUrl { get; private set; }

    /// <summary>The payment path of the last payment attempt, and the handler instance it came through.</summary>
    public PaymentPath? PaymentPath { get; private set; }

    public string? PaymentHandlerId { get; private set; }

    /// <summary>The platform's payment page while the buyer must finish paying there (<c>requires_escalation</c>).</summary>
    public string? PaymentUrl { get; private set; }

    /// <summary>What was charged, in minor units, once completed; counted against saved-card daily limits (ADR-0006).</summary>
    public long? ChargedAmountMinor { get; private set; }

    /// <summary>The linked buyer identity the session was completed for, if any (identity linking, ADR-0008).</summary>
    public string? LinkedIdentityId { get; private set; }

    /// <summary>
    /// The store customer whose saved card this checkout charges. The daily limit is counted per customer, not per
    /// link: a buyer who links again, or through a second agent, is still one buyer with one allowance.
    /// </summary>
    public string? ChargedCustomerRef { get; private set; }

    /// <summary>When the session first reached <c>ready_for_complete</c>; the checkout funnel's second step (ADR-0018).</summary>
    public DateTimeOffset? ReadyAt { get; private set; }

    public DateTimeOffset? CompletionStartedAt { get; private set; }

    /// <summary>When the buyer was first sent to the platform's payment page; the funnel's escalated branch (ADR-0018).</summary>
    public DateTimeOffset? EscalatedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public const string DefaultShippingDestinationId = "dest_1";

    /// <summary>
    /// How long a completion holds the session. A request that died mid-completion leaves it in
    /// <c>complete_in_progress</c>; after this lease a new Complete Checkout may take it over.
    /// </summary>
    public static readonly TimeSpan CompletionLease = TimeSpan.FromMinutes(2);

    public const int MaxDestinationIdLength = 64;

    /// <summary>
    /// The agent negotiated AP2 on some request of this checkout, so it was given the business's signature to have
    /// approved. From then on the checkout completes only with a mandate, whatever the completing request negotiates.
    /// </summary>
    public bool Ap2Negotiated { get; private set; }

    public void NoteAp2Negotiated() => Ap2Negotiated = true;

    public bool IsTerminal => Status is CheckoutStatus.Completed or CheckoutStatus.Canceled;

    /// <summary>The order is placed; the session now follows its payment, not the cart.</summary>
    public bool HasOrder => PlatformOrderRef is not null;

    /// <summary>The order waits for the buyer to pay on the platform's payment page.</summary>
    public bool IsAwaitingPayment => Status == CheckoutStatus.RequiresEscalation && HasOrder;

    /// <summary>
    /// The order is placed but its payment is not settled: the buyer is on the payment page, or the payment failed and
    /// the agent may try again. The platform's word on the order settles it either way.
    /// </summary>
    public bool HasUnsettledOrder => HasOrder && Status is CheckoutStatus.RequiresEscalation or CheckoutStatus.ReadyForComplete;

    /// <summary>Its status follows from the platform cart as read: open, and no order placed yet.</summary>
    public bool IsAssessable => !IsTerminal && !HasOrder && Status != CheckoutStatus.CompleteInProgress;

    public static CheckoutSession Start(
        string platformCartRef, string currency, string agentProfileUrl, CartSessionId? cartId, DateTimeOffset now, TimeSpan lifetime) =>
        new(CheckoutSessionId.New(), platformCartRef, currency, agentProfileUrl, cartId, now, lifetime);

    public bool BelongsTo(string agentProfileUrl) => string.Equals(AgentProfileUrl, agentProfileUrl, StringComparison.Ordinal);

    /// <summary>An expired session is canceled (checkout/index.md: <c>canceled</c> means invalid or expired).</summary>
    public bool ExpireIfDue(DateTimeOffset now)
    {
        // A placed order holds stock on the platform; its session ends with the order (canceled or paid), not the clock.
        if (IsTerminal || HasOrder || Status == CheckoutStatus.CompleteInProgress || now < ExpiresAt)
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
        _ when HasOrder => Result.Failure(CheckoutErrors.OrderPlaced),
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

        if (status == CheckoutStatus.ReadyForComplete)
        {
            ReadyAt ??= now;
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
            case CheckoutStatus.CompleteInProgress when !CompletionLeaseExpired(now):
                return Result.Failure(CheckoutErrors.CompleteInProgress);
            default:
                Status = CheckoutStatus.Canceled;
                PaymentUrl = null;
                CanceledAt = now;
                Touch(now);
                return Result.Success();
        }
    }

    /// <summary>
    /// Takes the session into <c>complete_in_progress</c> for one Complete Checkout: from <c>ready_for_complete</c>
    /// (a placed order whose payment failed included), or over a completion whose lease ran out. Not while the buyer
    /// may still be paying on the platform's page: a second payment could settle beside it.
    /// </summary>
    public Result BeginCompletion(DateTimeOffset now)
    {
        switch (Status)
        {
            case CheckoutStatus.Canceled:
                return Result.Failure(CheckoutErrors.AlreadyCanceled);
            case CheckoutStatus.Completed:
                return Result.Failure(CheckoutErrors.AlreadyCompleted);
            case CheckoutStatus.CompleteInProgress when !CompletionLeaseExpired(now):
                return Result.Failure(CheckoutErrors.CompleteInProgress);
            case CheckoutStatus.RequiresEscalation when HasOrder:
                return Result.Failure(CheckoutErrors.PaymentPending);
            case CheckoutStatus.ReadyForComplete:
            case CheckoutStatus.CompleteInProgress:
                Status = CheckoutStatus.CompleteInProgress;
                CompletionStartedAt = now;
                Touch(now);
                return Result.Success();
            default:
                return Result.Failure(CheckoutErrors.NotReadyForCompletion);
        }
    }

    /// <summary>
    /// Holds what this completion is about to charge to a linked buyer's saved card, so the buyer's daily limit counts it
    /// while it is in flight: two completions for one buyer then see each other's charge, and neither passes the limit unseen.
    /// </summary>
    public Result ReserveCharge(PaymentPath path, string linkedIdentityId, string customerRef, long amountMinor, DateTimeOffset now)
    {
        if (Status != CheckoutStatus.CompleteInProgress)
        {
            return Result.Failure(CheckoutErrors.NotCompleting);
        }

        PaymentPath = path;
        LinkedIdentityId = linkedIdentityId;
        ChargedCustomerRef = customerRef;
        ChargedAmountMinor = amountMinor;
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// The completion ended without paying: before the order was placed the status is assessed from the cart again;
    /// after, the order waits in <c>ready_for_complete</c> to be paid another way. A reserved charge is released.
    /// </summary>
    public Result AbandonCompletion(DateTimeOffset now)
    {
        if (Status != CheckoutStatus.CompleteInProgress)
        {
            return Result.Failure(CheckoutErrors.NotCompleting);
        }

        Status = CheckoutStatus.ReadyForComplete;
        CompletionStartedAt = null;
        ReleaseCharge();
        Touch(now);
        return Result.Success();
    }

    /// <summary>The platform placed the pending order: the cart became an order holding the stock.</summary>
    public Result RecordOrder(string orderRef, string? label, string? url, DateTimeOffset now)
    {
        if (Status != CheckoutStatus.CompleteInProgress || HasOrder)
        {
            return Result.Failure(CheckoutErrors.NotCompleting);
        }

        PlatformOrderRef = orderRef;
        OrderLabel = label;
        OrderUrl = url;
        Touch(now);
        return Result.Success();
    }

    /// <summary>The platform took the payment, or accepted it for later (cash on delivery): the order stands.</summary>
    public Result Complete(PaymentPath path, string handlerId, long amountMinor, string? linkedIdentityId, DateTimeOffset now)
    {
        if (!HasOrder || Status is not (CheckoutStatus.CompleteInProgress or CheckoutStatus.RequiresEscalation or CheckoutStatus.ReadyForComplete))
        {
            return Result.Failure(CheckoutErrors.NotCompleting);
        }

        Status = CheckoutStatus.Completed;
        PaymentPath = path;
        PaymentHandlerId = handlerId;
        ChargedAmountMinor = amountMinor;
        LinkedIdentityId = linkedIdentityId;
        PaymentUrl = null;
        CompletedAt = now;
        Touch(now);
        Raise(new CheckoutCompleted(Id, PlatformOrderRef!, AgentProfileUrl, Currency, amountMinor, OrderLabel, OrderUrl, now));
        return Result.Success();
    }

    /// <summary>
    /// The platform reports the order paid, or accepted for later payment, after the gateway's own attempt: the buyer paid
    /// on the platform's page, or settled an order whose payment had failed.
    /// </summary>
    public Result ConfirmPayment(long amountMinor, DateTimeOffset now) =>
        HasUnsettledOrder
            ? Complete(PaymentPath ?? Connectors.Definitions.PaymentPath.HostedPage, PaymentHandlerId ?? string.Empty, amountMinor, LinkedIdentityId, now)
            : Result.Failure(CheckoutErrors.NotCompleting);

    /// <summary>
    /// The buyer must pay on the platform's page (<c>requires_escalation</c>, its address the <c>continue_url</c>). A
    /// saved-card charge keeps its buyer and amount, so it counts toward the buyer's limit once the platform confirms it.
    /// </summary>
    public Result AwaitPayment(PaymentPath path, string handlerId, string paymentUrl, DateTimeOffset now)
    {
        if (Status != CheckoutStatus.CompleteInProgress || !HasOrder)
        {
            return Result.Failure(CheckoutErrors.NotCompleting);
        }

        Status = CheckoutStatus.RequiresEscalation;
        PaymentPath = path;
        PaymentHandlerId = handlerId;
        PaymentUrl = paymentUrl;
        EscalatedAt ??= now;
        Touch(now);
        return Result.Success();
    }

    /// <summary>The payment failed or was abandoned; the order still waits, and Complete Checkout may pay it another way.</summary>
    public Result PaymentFailed(DateTimeOffset now)
    {
        if (!HasOrder || Status is not (CheckoutStatus.CompleteInProgress or CheckoutStatus.RequiresEscalation or CheckoutStatus.ReadyForComplete))
        {
            return Result.Failure(CheckoutErrors.NotCompleting);
        }

        Status = CheckoutStatus.ReadyForComplete;
        PaymentUrl = null;
        ReleaseCharge();
        Touch(now);
        return Result.Success();
    }

    private void ReleaseCharge()
    {
        PaymentPath = null;
        PaymentHandlerId = null;
        LinkedIdentityId = null;
        ChargedCustomerRef = null;
        ChargedAmountMinor = null;
    }

    private bool CompletionLeaseExpired(DateTimeOffset now) => CompletionStartedAt is not { } started || now - started >= CompletionLease;

    private void Touch(DateTimeOffset now)
    {
        OpenCartId = IsTerminal ? null : CartId;
        UpdatedAt = now;
        Revision++;
    }
}
