namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <summary>The body of a transport-level refusal (4xx/5xx): discovery failures, idempotency conflicts and the like.</summary>
public sealed record UcpProtocolError(string Code, string Content, string? ContinueUrl = null);
