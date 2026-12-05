namespace UcpIntegrator.Application.Agents.Dtos;

/// <summary>A key as an admin sees it after issuing: its prefix, never the secret.</summary>
public sealed record ApiKeyDto(Guid Id, string Prefix, string Label, DateTimeOffset CreatedAt, DateTimeOffset? RevokedAt);
