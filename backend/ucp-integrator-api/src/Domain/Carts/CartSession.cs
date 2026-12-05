using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Carts;

/// <summary>
/// An agent's UCP cart: like a checkout session it only links the agent's id to the platform cart (ADR-0003). A
/// cart has no lifecycle beyond existing; a canceled or expired one is simply gone.
/// </summary>
public sealed class CartSession : AggregateRoot<CartSessionId>
{
    private CartSession(CartSessionId id, string platformCartRef, string currency, string agentProfileUrl, DateTimeOffset now, TimeSpan lifetime)
        : base(id)
    {
        PlatformCartRef = platformCartRef;
        Currency = currency;
        AgentProfileUrl = agentProfileUrl;
        Status = CartSessionStatus.Active;
        CreatedAt = now;
        UpdatedAt = now;
        ExpiresAt = now + lifetime;
    }

    /// <summary>For EF Core materialization.</summary>
    private CartSession()
        : base(default)
    {
        PlatformCartRef = string.Empty;
        Currency = string.Empty;
        AgentProfileUrl = string.Empty;
    }

    public string PlatformCartRef { get; }

    public string Currency { get; }

    public string AgentProfileUrl { get; }

    public CartSessionStatus Status { get; private set; }

    public int Revision { get; private set; } = 1;

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public static CartSession Start(string platformCartRef, string currency, string agentProfileUrl, DateTimeOffset now, TimeSpan lifetime) =>
        new(CartSessionId.New(), platformCartRef, currency, agentProfileUrl, now, lifetime);

    public bool BelongsTo(string agentProfileUrl) => string.Equals(AgentProfileUrl, agentProfileUrl, StringComparison.Ordinal);

    /// <summary>Whether agents can still see and use the cart.</summary>
    public bool IsAvailable(DateTimeOffset now) => Status == CartSessionStatus.Active && now < ExpiresAt;

    /// <summary>Activity keeps a cart alive: each use pushes its expiry out by <paramref name="lifetime"/>.</summary>
    public Result Use(DateTimeOffset now, TimeSpan lifetime)
    {
        if (!IsAvailable(now))
        {
            return Result.Failure(CartErrors.NotFound);
        }

        UpdatedAt = now;
        ExpiresAt = now + lifetime;
        Revision++;
        return Result.Success();
    }

    public Result Cancel(DateTimeOffset now)
    {
        if (!IsAvailable(now))
        {
            return Result.Failure(CartErrors.NotFound);
        }

        Status = CartSessionStatus.Canceled;
        UpdatedAt = now;
        Revision++;
        return Result.Success();
    }
}
