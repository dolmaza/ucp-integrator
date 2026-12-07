using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Auth.Commands.ChangePassword;

public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("admin.password.change");
}
