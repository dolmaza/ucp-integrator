namespace UcpIntegrator.Application.SigningKeys.Commands.EnsureActiveSigningKey;

/// <summary>On start: generates the first key when none is active, so the profile always publishes one.</summary>
public sealed record EnsureActiveSigningKeyCommand;
