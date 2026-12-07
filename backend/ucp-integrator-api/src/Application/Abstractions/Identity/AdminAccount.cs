namespace UcpIntegrator.Application.Abstractions.Identity;

/// <param name="TwoFactorEnabled">Signing in also takes a code from the admin's authenticator app (security review M7).</param>
public sealed record AdminAccount(Guid Id, string Email, IReadOnlyList<string> Roles, bool MustChangePassword, bool TwoFactorEnabled = false);

/// <summary>What an authenticator app needs: the key to type in, and the same as an <c>otpauth://</c> link for a QR code.</summary>
public sealed record TwoFactorSetup(string Key, string Uri);

/// <summary>Two-step sign-in just turned on: the account, and its one-time recovery codes.</summary>
public sealed record TwoFactorEnabled(AdminAccount Account, IReadOnlyList<string> RecoveryCodes);
