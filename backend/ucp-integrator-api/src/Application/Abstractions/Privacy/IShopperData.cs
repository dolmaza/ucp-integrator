namespace UcpIntegrator.Application.Abstractions.Privacy;

/// <summary>
/// What the gateway holds about one shopper (security review L8): for an access request, all of it in one document;
/// for an erasure request, all of it removed. A shopper is found by the phone they linked with or by their customer
/// reference at the store, and through either by every link, checkout and order that belongs to them.
/// </summary>
public interface IShopperData
{
    Task<ShopperDataExport> ExportAsync(ShopperSubject subject, CancellationToken cancellationToken);

    Task<ShopperErasure> EraseAsync(ShopperSubject subject, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <param name="Phone">E.164, or null.</param>
/// <param name="CustomerRef">The store's reference for the customer, or null.</param>
public sealed record ShopperSubject(string? Phone, string? CustomerRef);

/// <summary>Everything found. Payloads are the stored JSON, opened; null where the key that sealed one is no longer held.</summary>
public sealed record ShopperDataExport(
    IReadOnlyList<string> CustomerRefs,
    IReadOnlyList<ShopperLink> Links,
    IReadOnlyList<ShopperSignIn> SignIns,
    IReadOnlyList<ShopperCheckout> Checkouts,
    IReadOnlyList<ShopperOrder> Orders,
    IReadOnlyList<ShopperWebhook> OrderWebhooks,
    IReadOnlyList<ShopperCall> Calls)
{
    public bool IsEmpty => Links.Count + SignIns.Count + Checkouts.Count + Orders.Count + OrderWebhooks.Count + Calls.Count == 0;
}

public sealed record ShopperLink(
    Guid Id, string CustomerRef, string MaskedPhone, string? Phone, string? FullName, string? Email, IReadOnlyList<string> Scopes, string Locale,
    DateTimeOffset LinkedAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt);

public sealed record ShopperSignIn(Guid Id, string Status, string? MaskedPhone, string? MaskedEmail, DateTimeOffset CreatedAt);

public sealed record ShopperCheckout(
    string Id, string Status, string Currency, long? ChargedAmountMinor, string? PlatformOrderRef, string AgentProfileUrl, DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt, string? OrderSnapshot);

public sealed record ShopperOrder(Guid Id, string CheckoutId, string State, string? PlatformOrderRef, DateTimeOffset CreatedAt);

public sealed record ShopperWebhook(Guid Id, Guid OrderId, string Url, string Status, DateTimeOffset CreatedAt, string? Payload);

public sealed record ShopperCall(
    Guid Id, DateTimeOffset OccurredAt, string Operation, string? ResourceId, int StatusCode, string? Request, string? Response);

/// <summary>What an erasure removed.</summary>
/// <param name="ChargesKeptForTheDailyLimit">
/// Completed charges from the last day that still name the customer, so the daily saved-card limit holds. Erase again
/// after a day to clear them.
/// </param>
public sealed record ShopperErasure(
    int Links, int SignIns, int PhoneEvents, int CheckoutsUnlinked, int OrderSnapshots, int WebhookPayloads, int CallPayloads,
    int ChargesKeptForTheDailyLimit)
{
    public bool IsEmpty => Links + SignIns + PhoneEvents + CheckoutsUnlinked + OrderSnapshots + WebhookPayloads + CallPayloads == 0;
}
