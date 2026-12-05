namespace UcpIntegrator.Application.Ucp;

/// <summary>Error codes from the UCP registry (overview, Error Codes; checkout, Standard Errors) plus this gateway's own.</summary>
public static class UcpErrorCodes
{
    public const string InvalidProfileUrl = "invalid_profile_url";
    public const string ProfileUnreachable = "profile_unreachable";
    public const string ProfileMalformed = "profile_malformed";
    public const string VersionUnsupported = "version_unsupported";
    public const string CapabilitiesIncompatible = "capabilities_incompatible";

    public const string SignatureMissing = "signature_missing";
    public const string SignatureInvalid = "signature_invalid";
    public const string KeyNotFound = "key_not_found";
    public const string DigestMismatch = "digest_mismatch";
    public const string AlgorithmUnsupported = "algorithm_unsupported";
    public const string ProfileNotTrusted = "profile_not_trusted";

    /// <summary>This gateway's own: an <c>X-API-Key</c> that is unknown, revoked, or issued to another agent.</summary>
    public const string ApiKeyInvalid = "api_key_invalid";

    /// <summary>This gateway's own: the agent's per-minute budget is spent; <c>Retry-After</c> says when to come back.</summary>
    public const string RateLimited = "rate_limited";

    public const string InvalidRequest = "invalid_request";
    public const string RequestTooLarge = "request_too_large";
    public const string NotFound = "not_found";
    public const string Forbidden = "forbidden";
    public const string IdempotencyConflict = "idempotency_conflict";
    public const string RequestInProgress = "request_in_progress";
    public const string ServiceUnavailable = "service_unavailable";

    public const string Missing = "missing";
    public const string OutOfStock = "out_of_stock";
    public const string ItemUnavailable = "item_unavailable";
    public const string AddressUndeliverable = "address_undeliverable";
    public const string DiscountCodeInvalid = "discount_code_invalid";
    public const string FulfillmentOptionUnavailable = "fulfillment_option_unavailable";
    public const string AlreadyCanceled = "already_canceled";
    public const string AlreadyCompleted = "already_completed";
    public const string InvalidState = "invalid_state";

    public const string PaymentFailed = "payment_failed";

    /// <summary>This gateway's own: the instrument names a handler the store does not offer, or lacks what that handler needs.</summary>
    public const string PaymentInstrumentInvalid = "payment_instrument_invalid";

    /// <summary>This gateway's own: the order is placed and waits for the buyer to pay on the store's payment page.</summary>
    public const string PaymentPending = "payment_pending";

    /// <summary>This gateway's own: a saved-card payment is outside the store's limits (ADR-0006).</summary>
    public const string PaymentLimitExceeded = "payment_limit_exceeded";

    public const string IdentityRequired = "identity_required";
}
