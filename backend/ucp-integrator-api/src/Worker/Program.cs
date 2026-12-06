using UcpIntegrator.Application;
using UcpIntegrator.Infrastructure;
using UcpIntegrator.Worker.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Docker secrets: a file named Jwt__SigningKeyPem holds that setting, so keys stay out of the environment.
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);

builder.AddWorkerObservability();
builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddWorkerInfrastructure(builder.Configuration)
    .AddWorkerJobs(builder.Configuration);

var app = builder.Build();

app.MapProbes();

app.Run();
