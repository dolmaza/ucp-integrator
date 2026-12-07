using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Secrets.Commands.SetSecret;

/// <param name="Value">The new value, or null to leave the stored one.</param>
/// <param name="AllowedHosts">
/// The hosts a connector may send the secret to, or null to leave them. Only an admin sends them: whoever can name a
/// secret's hosts can read the secret.
/// </param>
public sealed record SetSecretCommand(string Name, string? Value, IReadOnlyList<string>? AllowedHosts = null) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("secret.set", Name, ("valueChanged", Value is not null), ("allowedHosts", AllowedHosts));
}
