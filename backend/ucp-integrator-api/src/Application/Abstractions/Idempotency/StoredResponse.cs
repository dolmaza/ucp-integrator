namespace UcpIntegrator.Application.Abstractions.Idempotency;

public sealed record StoredResponse(int StatusCode, string ContentType, byte[] Body, string? Location = null);
