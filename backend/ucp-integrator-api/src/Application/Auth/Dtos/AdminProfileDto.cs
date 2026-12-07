using UcpIntegrator.Application.Abstractions.Identity;

namespace UcpIntegrator.Application.Auth.Dtos;

public sealed record AdminProfileDto(Guid Id, string Email, IReadOnlyList<string> Roles, bool MustChangePassword, bool TwoFactorEnabled = false)
{
    public static AdminProfileDto From(AdminAccount account) =>
        new(account.Id, account.Email, account.Roles, account.MustChangePassword, account.TwoFactorEnabled);
}
