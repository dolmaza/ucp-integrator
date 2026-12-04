namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>Platform failures in the integrator's own vocabulary, whatever the platform called them.</summary>
public enum CanonicalErrorCode
{
    NotFound,
    InvalidInput,
    OutOfStock,
    DiscountInvalid,
    PaymentDeclined,
    Conflict,
    Unauthorized,
    RateLimited,
    Unavailable,
    Unknown,
}
