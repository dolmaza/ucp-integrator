using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application;
using UcpIntegrator.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability();
builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddPresentation(builder.Configuration);

var app = builder.Build();

app.UsePresentationPipeline();
app.MapEndpoints();

app.Run();
