using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Identity;

public interface IIdentityService
{
    /// <summary>
    /// Verifies credentials, applying lockout. Every failure — unknown email, wrong password,
    /// locked account — returns the same error so callers cannot enumerate accounts.
    /// </summary>
    Task<Result<AdminAccount>> AuthenticateAsync(string email, string password, CancellationToken cancellationToken);

    Task<AdminAccount?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<Result<AdminAccount>> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken);
}
