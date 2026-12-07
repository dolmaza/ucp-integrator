using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Ucp;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Ucp;

namespace UcpIntegrator.Api.Extensions;

public static class SecurityExtensions
{
    private static readonly byte[] UcpRateLimitRefusal = UcpProtocolErrors.Of(
        StatusCodes.Status429TooManyRequests, UcpErrorCodes.RateLimited,
        "Too many requests from this address. Retry after the Retry-After interval.").Body;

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
                ClientNetwork.Of(ctx.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.OAuthPermitLimit, Window = TimeSpan.FromMinutes(1) }));
            o.AddPolicy(RateLimitPolicies.CodeSend, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ClientNetwork.Of(ctx.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.CodeSendPermitLimit, Window = TimeSpan.FromHours(1) }));
            o.AddPolicy(RateLimitPolicies.Ucp, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ClientNetwork.Of(ctx.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.UcpPermitLimit, Window = TimeSpan.FromMinutes(1) }));
            o.AddPolicy(RateLimitPolicies.PaymentReturn, ctx => RateLimitPartition.GetFixedWindowLimiter(
                "return:" + ClientNetwork.Of(ctx.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PaymentReturnPermitLimit, Window = TimeSpan.FromMinutes(1) }));
            o.AddPolicy(RateLimitPolicies.PlatformWebhook, ctx => RateLimitPartition.GetFixedWindowLimiter(
                "webhook:" + ClientNetwork.Of(ctx.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PlatformWebhookPermitLimit, Window = TimeSpan.FromMinutes(1) }));
            o.OnRejected = async (rejected, _) =>
            {
                var http = rejected.HttpContext;
                if (http.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName != RateLimitPolicies.Ucp)
                {
                    return;
                }

                // Agents read UCP errors, so the refusal is one. It is written unsigned: signing costs far more than
                // refusing, and this is the answer a flood gets.
                UcpPipeline.EchoRequestId(http);
                var retryAfter = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait : TimeSpan.FromMinutes(1);
                http.Response.Headers.RetryAfter =
                    Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                http.Response.ContentType = UcpHttpResponse.ContentType;
                await http.Response.Body.WriteAsync(UcpRateLimitRefusal, http.RequestAborted);
            };
        });

        return services;
    }
}
