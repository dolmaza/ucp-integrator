using UcpIntegrator.Application.Abstractions.Identity;

namespace UcpIntegrator.Application.Auth.Dtos;

public sealed record AuthSessionDto(IssuedToken AccessToken, IssuedToken RefreshToken, AdminProfileDto Profile);
