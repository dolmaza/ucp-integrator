namespace UcpIntegrator.Application.Connectors.Commands.StartDraft;

/// <param name="FromVersion">The version to copy; by default the live one.</param>
public sealed record StartDraftCommand(int? FromVersion);
