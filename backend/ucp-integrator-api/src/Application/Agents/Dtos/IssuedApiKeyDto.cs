namespace UcpIntegrator.Application.Agents.Dtos;

/// <param name="Secret">The whole key. Shown once: only its hash is kept.</param>
public sealed record IssuedApiKeyDto(ApiKeyDto Key, string Secret);
