using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Application.Abstractions.Identity;

namespace UcpIntegrator.Api.Extensions;

public static class SecurityExtensions
{
    public static IServiceCollection AddAdminAuthorization(this IServiceCollection services, IConfiguration configuration)
    {
        var fullyAuthenticated = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(ctx => !ctx.User.HasClaim(c => c.Type == AdminClaims.PasswordChangeRequired))
            .Build();

        services.AddAuthorizationBuilder()
            .SetDefaultPolicy(fullyAuthenticated)
            .SetFallbackPolicy(fullyAuthenticated)
            .AddPolicy(AuthorizationPolicies.AllowPendingPasswordChange, p => p.RequireAuthenticatedUser())
            .AddPolicy(AuthorizationPolicies.ManageIntegration, p => p
                .Combine(fullyAuthenticated)
                .RequireRole(AdminRoles.Admin, AdminRoles.Integrator))
            .AddPolicy(AuthorizationPolicies.ManageSecurity, p => p
                .Combine(fullyAuthenticated)
                .RequireRole(AdminRoles.Admin))
            .AddPolicy(AuthorizationPolicies.ManagePayments, p => p
                .Combine(fullyAuthenticated)
                .RequireRole(AdminRoles.Admin))
            .AddPolicy(AuthorizationPolicies.ManageIdentityLinking, p => p
                .Combine(fullyAuthenticated)
                .RequireRole(AdminRoles.Admin))
            .AddPolicy(AuthorizationPolicies.RevealPersonalData, p => p
                .Combine(fullyAuthenticated)
                .RequireRole(AdminRoles.Admin));

        var limits = configuration.GetSection(AuthRateLimitOptions.SectionName).Get<AuthRateLimitOptions>() ?? new();
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(RateLimitPolicies.Auth, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PermitLimit, Window = limits.Window }));
            o.AddPolicy(RateLimitPolicies.OAuth, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.OAuthPermitLimit, Window = TimeSpan.FromMinutes(1) }));
        });

        return services;
    }
}
