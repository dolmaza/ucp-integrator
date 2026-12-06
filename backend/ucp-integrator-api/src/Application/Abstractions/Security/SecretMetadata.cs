namespace UcpIntegrator.Application.Abstractions.Security;

/// <param name="AllowedHosts">The hosts a connector may send the secret to (<see cref="SecretHosts"/>); empty for a secret no connector may use.</param>
public sealed record SecretMetadata(string Name, DateTimeOffset UpdatedAt, IReadOnlyList<string> AllowedHosts);
