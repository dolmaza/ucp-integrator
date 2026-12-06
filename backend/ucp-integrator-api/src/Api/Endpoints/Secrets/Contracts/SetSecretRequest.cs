namespace UcpIntegrator.Api.Endpoints.Secrets.Contracts;

/// <param name="Value">The new value; omit it to change only the allowed hosts.</param>
/// <param name="AllowedHosts">
/// The hosts a connector may send the secret to (a host, or host:port). Admin only; omit it to leave them as they are.
/// A new secret starts with none, so no connector can use it until an admin lists its hosts.
/// </param>
public sealed record SetSecretRequest(string? Value, IReadOnlyList<string>? AllowedHosts = null);
