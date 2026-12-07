using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Auth;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Identity;

internal sealed partial class IdentityService(
    UserManager<AdminUser> users,
    IPasswordHasher<AdminUser> hasher,
    ILogger<IdentityService> logger) : IIdentityService
{
    // Verifying against a throwaway hash when the email is unknown keeps the response time
    // indistinguishable from a wrong password, so timing cannot reveal which accounts exist.
    private static readonly Lazy<string> DecoyHash =
        new(() => new PasswordHasher<AdminUser>().HashPassword(new AdminUser(), Guid.NewGuid().ToString()));

    public async Task<Result<AdminAccount>> AuthenticateAsync(string email, string password, string? code, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            hasher.VerifyHashedPassword(new AdminUser(), DecoyHash.Value, password);
            return AuthErrors.InvalidCredentials;
        }

        if (await users.IsLockedOutAsync(user))
        {
            LogLockedOut(logger, user.Id);
            return AuthErrors.InvalidCredentials;
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            LogFailedLogin(logger, user.Id);
            return AuthErrors.InvalidCredentials;
        }

        if (user.TwoFactorEnabled)
        {
            // Only now, with the password proven, is the second step asked for: it tells a guesser nothing new.
            var entered = Compact(code);
            if (entered.Length == 0)
            {
                return AuthErrors.SecondFactorRequired;
            }

            if (!await IsSecondFactorAsync(user, entered))
            {
                await users.AccessFailedAsync(user);
                LogFailedSecondFactor(logger, user.Id);
                return AuthErrors.InvalidSecondFactor;
            }
        }

        await users.ResetAccessFailedCountAsync(user);
        return await ToAccountAsync(user);
    }

    public async Task<Result<TwoFactorSetup>> BeginTwoFactorSetupAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return AuthErrors.NotAuthenticated;
        }

        if (user.TwoFactorEnabled)
        {
            return AuthErrors.SecondFactorAlreadyOn;
        }

        await users.ResetAuthenticatorKeyAsync(user);
        var key = await users.GetAuthenticatorKeyAsync(user) ?? string.Empty;
        var label = Uri.EscapeDataString($"{AuthenticatorIssuer}:{user.Email}");
        return new TwoFactorSetup(key, $"otpauth://totp/{label}?secret={key}&issuer={Uri.EscapeDataString(AuthenticatorIssuer)}&digits=6&period=30");
    }

    public async Task<Result<TwoFactorEnabled>> EnableTwoFactorAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return AuthErrors.NotAuthenticated;
        }

        if (user.TwoFactorEnabled)
        {
            return AuthErrors.SecondFactorAlreadyOn;
        }

        if (string.IsNullOrEmpty(await users.GetAuthenticatorKeyAsync(user)))
        {
            return AuthErrors.SecondFactorNotSetUp;
        }

        if (!await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, Compact(code)))
        {
            return AuthErrors.InvalidSetupCode;
        }

        await users.SetTwoFactorEnabledAsync(user, true);
        var recovery = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? [];
        LogTwoFactor(logger, user.Id, "on");
        return new TwoFactorEnabled(await ToAccountAsync(user), [.. recovery]);
    }

    public async Task<Result<AdminAccount>> DisableTwoFactorAsync(Guid userId, string password, CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return AuthErrors.NotAuthenticated;
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return AuthErrors.IncorrectCurrentPassword;
        }

        await users.SetTwoFactorEnabledAsync(user, false);

        // The old key and codes are forgotten: turning it on again starts from a new key.
        await users.ResetAuthenticatorKeyAsync(user);
        await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 0);
        LogTwoFactor(logger, user.Id, "off");
        return await ToAccountAsync(user);
    }

    private const string AuthenticatorIssuer = "UCP Integrator";
    private const int RecoveryCodeCount = 10;

    /// <summary>Six digits are the authenticator's code; anything else is tried as a recovery code, which works once.</summary>
    private async Task<bool> IsSecondFactorAsync(AdminUser user, string entered) =>
        entered.Length == 6 && entered.All(char.IsAsciiDigit)
            ? await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, entered)
            : (await users.RedeemTwoFactorRecoveryCodeAsync(user, entered)).Succeeded;

    /// <summary>Codes as people type them: "123 456", with spaces.</summary>
    private static string Compact(string? code) => string.Concat((code ?? string.Empty).Where(c => !char.IsWhiteSpace(c)));

    public async Task<AdminAccount?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        await users.FindByIdAsync(userId.ToString()) is { } user ? await ToAccountAsync(user) : null;

    public async Task<Result<AdminAccount>> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return AuthErrors.NotAuthenticated;
        }

        var changed = await users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!changed.Succeeded)
        {
            return changed.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
                ? AuthErrors.IncorrectCurrentPassword
                : Error.Validation("Auth.WeakPassword", string.Join(" ", changed.Errors.Select(e => e.Description)));
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await users.UpdateAsync(user);
        }

        return await ToAccountAsync(user);
    }

    private async Task<AdminAccount> ToAccountAsync(AdminUser user) =>
        new(user.Id, user.Email ?? string.Empty, [.. await users.GetRolesAsync(user)], user.MustChangePassword, user.TwoFactorEnabled);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed sign-in for admin {UserId}: wrong second-step code")]
    private static partial void LogFailedSecondFactor(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Two-step sign-in for admin {UserId} turned {State}")]
    private static partial void LogTwoFactor(ILogger logger, Guid userId, string state);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed sign-in for admin {UserId}")]
    private static partial void LogFailedLogin(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in refused: admin {UserId} is locked out")]
    private static partial void LogLockedOut(ILogger logger, Guid userId);
}
