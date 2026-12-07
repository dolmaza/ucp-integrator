using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.SigningKeys.Commands.RevokeSigningKey;

/// <summary>Withdraws a retired key from the profile at once, ending its grace period (e.g. after a compromise).</summary>
public sealed record RevokeSigningKeyCommand(string KeyId) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("signing_key.revoke", KeyId);
}
