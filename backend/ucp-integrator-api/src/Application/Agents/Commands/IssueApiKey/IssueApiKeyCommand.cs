namespace UcpIntegrator.Application.Agents.Commands.IssueApiKey;

public sealed record IssueApiKeyCommand(Guid AgentId, string? Label);
