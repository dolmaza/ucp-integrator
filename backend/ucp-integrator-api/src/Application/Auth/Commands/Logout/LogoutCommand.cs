using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Auth.Commands.Logout;

public sealed record LogoutCommand(string? RefreshToken) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("admin.logout");
}
