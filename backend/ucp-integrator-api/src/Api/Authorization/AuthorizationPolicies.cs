namespace UcpIntegrator.Api.Authorization;

public static class AuthorizationPolicies
{
    /// <summary>
    /// Authenticated, including accounts that still owe a forced password change. Only the endpoints
    /// needed to perform that change use it; everything else requires a fully authenticated admin.
    /// </summary>
    public const string AllowPendingPasswordChange = nameof(AllowPendingPasswordChange);

    /// <summary>Change how the gateway talks to the store: the connector, its tests and publishing, and credentials.</summary>
    public const string ManageIntegration = nameof(ManageIntegration);

    /// <summary>Change what protects the gateway: the security policy and its signing keys. Admins only.</summary>
    public const string ManageSecurity = nameof(ManageSecurity);

    /// <summary>Change how agents pay: the payment paths and the saved-card guardrails and liability. Admins only.</summary>
    public const string ManagePayments = nameof(ManagePayments);

    /// <summary>Change identity linking: its settings, SMS, OAuth clients, and revoking linked identities. Admins only.</summary>
    public const string ManageIdentityLinking = nameof(ManageIdentityLinking);

    /// <summary>Open the sealed payloads of an audit entry; every reveal is itself recorded (ADR-0018). Admins only.</summary>
    public const string RevealPersonalData = nameof(RevealPersonalData);
}
