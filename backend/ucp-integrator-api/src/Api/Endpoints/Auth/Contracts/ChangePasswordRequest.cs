namespace UcpIntegrator.Api.Endpoints.Auth.Contracts;

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
