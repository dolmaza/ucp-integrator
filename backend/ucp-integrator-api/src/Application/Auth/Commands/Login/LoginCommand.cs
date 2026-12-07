using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Auth.Commands.Login;

public sealed record LoginCommand(string Email, string Password) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("admin.login", Email);
}
