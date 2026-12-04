namespace UcpIntegrator.Application.Connectors.Commands.RollBack;

/// <summary>Makes an earlier published version the live one again.</summary>
public sealed record RollBackCommand(int VersionNumber);
