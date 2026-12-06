using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application;
using UcpIntegrator.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Docker secrets: a file named Jwt__SigningKeyPem holds that setting, so keys stay out of the environment.
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);

builder.AddObservability();
builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddPresentation(builder.Configuration);

var app = builder.Build();

app.UsePresentationPipeline();
app.MapEndpoints();

app.Run();
