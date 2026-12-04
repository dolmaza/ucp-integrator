namespace UcpIntegrator.Application.Abstractions.Identity;

public static class AdminRoles
{
    public const string Admin = "Admin";
    public const string Integrator = "Integrator";
    public const string Viewer = "Viewer";

    public static IReadOnlyList<string> All { get; } = [Admin, Integrator, Viewer];
}
