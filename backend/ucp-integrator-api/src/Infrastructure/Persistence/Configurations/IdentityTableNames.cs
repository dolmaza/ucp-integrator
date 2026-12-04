using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Infrastructure.Identity;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

/// <summary>Identity hard-codes PascalCase "AspNet*" table names; these replace them with the schema's snake_case ones.</summary>
internal static class IdentityTableNames
{
    public static ModelBuilder UseAdminIdentityTableNames(this ModelBuilder builder)
    {
        builder.Entity<AdminUser>().ToTable("admin_users");
        builder.Entity<IdentityRole<Guid>>().ToTable("admin_roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("admin_user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("admin_user_claims");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("admin_role_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("admin_user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("admin_user_tokens");
        return builder;
    }
}
