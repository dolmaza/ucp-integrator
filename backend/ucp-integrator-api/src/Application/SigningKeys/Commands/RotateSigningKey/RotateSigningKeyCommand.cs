using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.SigningKeys.Commands.RotateSigningKey;

/// <summary>Generates a new active key; the current one retires and stays published through the grace period.</summary>
public sealed record RotateSigningKeyCommand : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("signing_key.rotate");
}
