using Microsoft.AspNetCore.Identity;

namespace UcpIntegrator.Infrastructure.Identity;

public sealed class AdminUser : IdentityUser<Guid>
{
    public bool MustChangePassword { get; set; }
}
