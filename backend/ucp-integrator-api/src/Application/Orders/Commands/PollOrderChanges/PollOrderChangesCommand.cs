namespace UcpIntegrator.Application.Orders.Commands.PollOrderChanges;

/// <summary>Asks the platform which orders changed since the last poll: the fallback when its webhooks don't arrive.</summary>
public sealed record PollOrderChangesCommand;
