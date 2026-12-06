namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>A secret as a connector gets it: the value together with the hosts it may go to.</summary>
public sealed record ConnectorSecret(string Value, IReadOnlyList<string> AllowedHosts)
{
    public bool MaySendTo(Uri destination) => SecretHosts.Allow(AllowedHosts, destination);
}
