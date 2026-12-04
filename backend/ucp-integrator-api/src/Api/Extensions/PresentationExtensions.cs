using Microsoft.Extensions.Diagnostics.HealthChecks;
using UcpIntegrator.Api.Middleware;

namespace UcpIntegrator.Api.Extensions;

public static class PresentationExtensions
{
    public const string AdminUiCorsPolicy = "AdminUi";

    public static IServiceCollection AddPresentation(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddOpenApi();

        services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: [EndpointExtensions.LivenessTag]);

        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        services.AddCors(o => o.AddPolicy(AdminUiCorsPolicy, p => p
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));

        return services.AddEndpointGroups();
    }

    public static WebApplication UsePresentationPipeline(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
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
        return app;
    }
}
