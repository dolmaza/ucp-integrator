using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Identity;

namespace UcpIntegrator.Infrastructure.Identity.Seeding;

internal sealed partial class AdminAccountSeeder(
    UserManager<AdminUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    IOptions<BootstrapAdminOptions> bootstrap,
    IHostEnvironment environment,
    ILogger<AdminAccountSeeder> logger)
{
    public const string DevelopmentPassword = "Dev!Passw0rd";

    private static readonly (string Email, string Role, bool MustChangePassword)[] DevelopmentAccounts =
    [
        ("admin@local.dev", AdminRoles.Admin, false),
        ("integrator@local.dev", AdminRoles.Integrator, false),
        ("viewer@local.dev", AdminRoles.Viewer, false),
        ("firstrun@local.dev", AdminRoles.Admin, true),
        ("twostep@local.dev", AdminRoles.Admin, false),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        foreach (var role in AdminRoles.All)
        {
            if (!await roles.RoleExistsAsync(role))
            {
                EnsureSucceeded(await roles.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.CreateVersion7() }), role);
            }
        }

        await SeedBootstrapAdminAsync(cancellationToken);

        if (environment.IsDevelopment())
        {
            foreach (var (email, role, mustChangePassword) in DevelopmentAccounts)
            {
                await CreateIfMissingAsync(email, DevelopmentPassword, role, mustChangePassword);
            }
        }
    }

    private async Task SeedBootstrapAdminAsync(CancellationToken cancellationToken)
    {
        if (await users.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        if (bootstrap.Value is { Email: { Length: > 0 } email, Password: { Length: > 0 } password })
        {
            await CreateIfMissingAsync(email, password, AdminRoles.Admin, mustChangePassword: true);
            LogBootstrapAdminCreated(logger);
        }
        else if (!environment.IsDevelopment())
        {
            LogNoAdmin(logger);
        }
    }

    private async Task CreateIfMissingAsync(string email, string password, string role, bool mustChangePassword)
    {
        if (await users.FindByEmailAsync(email) is not null)
        {
            return;
        }

        var user = new AdminUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            MustChangePassword = mustChangePassword,
        };

        EnsureSucceeded(await users.CreateAsync(user, password), email);
        EnsureSucceeded(await users.AddToRoleAsync(user, role), email);
    }

    private static void EnsureSucceeded(IdentityResult result, string subject)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Seeding '{subject}' failed: {string.Join(" ", result.Errors.Select(e => e.Description))}");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Bootstrap Admin account created; it must change its password at first sign-in")]
    private static partial void LogBootstrapAdminCreated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "No admin account exists. Set Bootstrap__Admin__Email and Bootstrap__Admin__Password to create the first Admin.")]
    private static partial void LogNoAdmin(ILogger logger);
}
