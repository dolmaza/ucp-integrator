using Microsoft.AspNetCore.Http;
using UcpIntegrator.Application.Abstractions.Identity;

namespace UcpIntegrator.Infrastructure.Identity;

internal sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid? Id =>
        accessor.HttpContext?.User.FindFirst(AdminClaims.Subject)?.Value is { } sub && Guid.TryParse(sub, out var id)
            ? id
            : null;

    public string? ClientAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
