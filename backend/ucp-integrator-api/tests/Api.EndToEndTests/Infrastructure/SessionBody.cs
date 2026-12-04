namespace UcpIntegrator.Api.EndToEndTests.Infrastructure;

public sealed record SessionBody(string AccessToken, DateTimeOffset AccessTokenExpiresAt, ProfileBody Profile);
