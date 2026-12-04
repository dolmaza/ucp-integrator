namespace UcpIntegrator.Application.Abstractions.Identity;

/// <summary>Claim names this API mints into admin access tokens.</summary>
public static class AdminClaims
{
    public const string Subject = "sub";
    public const string Role = "role";

    /// <summary>Present (value <c>true</c>) while the account must change its password before doing anything else.</summary>
    public const string PasswordChangeRequired = "pwd_change";
}
