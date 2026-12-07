using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Identity;

public interface IIdentityService
{
    /// <summary>
    /// Verifies credentials, applying lockout. Every failure — unknown email, wrong password,
    /// locked account — returns the same error so callers cannot enumerate accounts.
    /// </summary>
    /// <param name="code">
    /// For an account with two-step sign-in: the authenticator's six digits, or a recovery code. Asked for only
    /// once the password is right; a wrong one counts toward lockout as a wrong password does.
    /// </param>
    Task<Result<AdminAccount>> AuthenticateAsync(string email, string password, string? code, CancellationToken cancellationToken);

    /// <summary>A new authenticator key for the account. Nothing changes at sign-in until <see cref="EnableTwoFactorAsync"/>.</summary>
    Task<Result<TwoFactorSetup>> BeginTwoFactorSetupAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Turns two-step sign-in on if <paramref name="code"/> is the authenticator's current one.</summary>
    Task<Result<TwoFactorEnabled>> EnableTwoFactorAsync(Guid userId, string code, CancellationToken cancellationToken);

    /// <summary>Turns two-step sign-in off and forgets the key and the recovery codes.</summary>
    Task<Result<AdminAccount>> DisableTwoFactorAsync(Guid userId, string password, CancellationToken cancellationToken);

    Task<AdminAccount?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<Result<AdminAccount>> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken);
}
