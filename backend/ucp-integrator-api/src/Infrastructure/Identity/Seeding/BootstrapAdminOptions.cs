namespace UcpIntegrator.Infrastructure.Identity.Seeding;

/// <summary>The first Admin, created only while no admin account exists. It must change its password at first sign-in.</summary>
public sealed class BootstrapAdminOptions
{
    public const string SectionName = "Bootstrap:Admin";

    public string? Email { get; init; }

    public string? Password { get; init; }
}
