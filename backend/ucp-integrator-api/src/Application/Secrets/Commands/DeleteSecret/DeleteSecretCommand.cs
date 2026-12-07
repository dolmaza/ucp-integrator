using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Secrets.Commands.DeleteSecret;

public sealed record DeleteSecretCommand(string Name) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("secret.delete", Name);
}
