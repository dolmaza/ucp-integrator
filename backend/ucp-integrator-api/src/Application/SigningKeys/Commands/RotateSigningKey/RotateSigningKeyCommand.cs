namespace UcpIntegrator.Application.SigningKeys.Commands.RotateSigningKey;

/// <summary>Generates a new active key; the current one retires and stays published through the grace period.</summary>
public sealed record RotateSigningKeyCommand;
