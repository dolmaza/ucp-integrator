namespace UcpIntegrator.Application.Abstractions.Identity;

public sealed record IssuedToken(string Value, DateTimeOffset ExpiresAt);
