namespace UcpIntegrator.Api.EndToEndTests.Infrastructure;

public sealed record ProfileBody(Guid Id, string Email, IReadOnlyList<string> Roles, bool MustChangePassword, bool TwoFactorEnabled = false);
