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

    public async Task<Result<AdminAccount>> AuthenticateAsync(string email, string password, CancellationToken cancellationToken)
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

        await users.ResetAccessFailedCountAsync(user);
        return await ToAccountAsync(user);
    }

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
        new(user.Id, user.Email ?? string.Empty, [.. await users.GetRolesAsync(user)], user.MustChangePassword);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed sign-in for admin {UserId}")]
    private static partial void LogFailedLogin(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in refused: admin {UserId} is locked out")]
    private static partial void LogLockedOut(ILogger logger, Guid userId);
}
