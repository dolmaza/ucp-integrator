namespace UcpIntegrator.Application.Ap2;

/// <summary>The AP2 error codes (payment_ap2_mandate.json#/$defs/error_code).</summary>
public static class Ap2ErrorCodes
{
    public const string MandateRequired = "mandate_required";
    public const string AgentMissingKey = "agent_missing_key";
    public const string MandateInvalidSignature = "mandate_invalid_signature";
    public const string MandateExpired = "mandate_expired";
    public const string MandateScopeMismatch = "mandate_scope_mismatch";
    public const string MerchantAuthorizationInvalid = "merchant_authorization_invalid";
    public const string MerchantAuthorizationMissing = "merchant_authorization_missing";
}

/// <summary>Why a checkout mandate was not accepted: one of <see cref="Ap2ErrorCodes"/> and a sentence for the agent.</summary>
public sealed record Ap2Failure(string Code, string Message)
{
    public static Ap2Failure MissingKey(string message) => new(Ap2ErrorCodes.AgentMissingKey, message);

    public static Ap2Failure InvalidSignature(string message) => new(Ap2ErrorCodes.MandateInvalidSignature, message);

    public static Ap2Failure Expired(string message) => new(Ap2ErrorCodes.MandateExpired, message);

    public static Ap2Failure ScopeMismatch(string message) => new(Ap2ErrorCodes.MandateScopeMismatch, message);

    public static Ap2Failure MerchantAuthorization(string message) => new(Ap2ErrorCodes.MerchantAuthorizationInvalid, message);
}
