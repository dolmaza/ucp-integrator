namespace UcpIntegrator.Api.Authorization;

public static class AuthorizationPolicies
{
    /// <summary>
    /// Authenticated, including accounts that still owe a forced password change. Only the endpoints
    /// needed to perform that change use it; everything else requires a fully authenticated admin.
    /// </summary>
    public const string AllowPendingPasswordChange = nameof(AllowPendingPasswordChange);
}
