using UcpIntegrator.Application;
using UcpIntegrator.Infrastructure;
using UcpIntegrator.Worker.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.AddWorkerObservability();
builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddWorkerInfrastructure(builder.Configuration)
    .AddWorkerJobs(builder.Configuration);

var app = builder.Build();

app.MapProbes();

app.Run();
