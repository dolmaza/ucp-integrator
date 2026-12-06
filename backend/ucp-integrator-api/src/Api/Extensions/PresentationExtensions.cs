using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using UcpIntegrator.Api.Middleware;
using UcpIntegrator.Api.OpenApi;
using UcpIntegrator.Api.Ucp;
using UcpIntegrator.Infrastructure;

namespace UcpIntegrator.Api.Extensions;

public static class PresentationExtensions
{
    public const string AdminUiCorsPolicy = "AdminUi";

    public static IServiceCollection AddPresentation(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddProblemDetails();
        services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            // The web default also reads numbers from strings, which the OpenAPI document then types as "integer or string".
            o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddScoped<UcpPipeline>();
        services.AddSingleton<UcpCallObserver>();
        services.AddScoped<UcpIntegrator.Api.Mcp.McpServer>();
        services.AddOpenApi(o =>
        {
            // 3.0 spells nullability as `nullable: true`; the client generator misreads 3.1's ["null", "string"] type arrays.
            o.OpenApiVersion = Microsoft.OpenApi.OpenApiSpecVersion.OpenApi3_0;
            o.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
            o.AddOperationTransformer<BearerSecuritySchemeTransformer>();
        });

        services.AddReverseProxySupport(configuration);

        services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: [EndpointExtensions.LivenessTag]);

        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        services.AddCors(o => o.AddPolicy(AdminUiCorsPolicy, p => p
            .WithOrigins(allowedOrigins)
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
            .WithHeaders("Authorization", "Content-Type", "Accept-Language", "Idempotency-Key")
            .AllowCredentials()));

        return services
            .AddApiStartupTasks()
            .AddAdminAuthorization(configuration)
            .AddEndpointGroups();
    }

    public static WebApplication UsePresentationPipeline(this WebApplication app)
    {
        // First: everything after it (HSTS, rate limits, the profile's URLs, signature checks) needs the client's view.
        if (app.Services.GetRequiredService<IOptions<ReverseProxyOptions>>().Value.Enabled)
        {
            app.UseForwardedHeaders();
        }

        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseMiddleware<SecurityHeadersMiddleware>();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
            app.UseSwaggerUI(o =>
            {
                o.SwaggerEndpoint("/openapi/v1.json", "UCP Integrator API v1");
                o.EnablePersistAuthorization();
            });
        }
        else
        {
            app.UseHsts();
        }

        app.UseCors(AdminUiCorsPolicy);
        app.UseMiddleware<UnmatchedRouteMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        return app;
    }
}
