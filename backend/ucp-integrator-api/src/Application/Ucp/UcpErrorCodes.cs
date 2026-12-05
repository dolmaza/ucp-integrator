namespace UcpIntegrator.Application.Ucp;

/// <summary>Error codes from the UCP registry (overview, Error Codes; checkout, Standard Errors) plus this gateway's own.</summary>
public static class UcpErrorCodes
{
    public const string InvalidProfileUrl = "invalid_profile_url";
    public const string ProfileUnreachable = "profile_unreachable";
    public const string ProfileMalformed = "profile_malformed";
    public const string VersionUnsupported = "version_unsupported";
    public const string CapabilitiesIncompatible = "capabilities_incompatible";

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
}
