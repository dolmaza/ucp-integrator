namespace UcpIntegrator.Application.Abstractions.Identity;

public sealed record AdminAccount(Guid Id, string Email, IReadOnlyList<string> Roles, bool MustChangePassword);
