using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Linking.Commands.RotateOAuthClientSecret;

public sealed record RotateOAuthClientSecretCommand(Guid Id) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("oauth_client.secret.rotate", Id);
}
