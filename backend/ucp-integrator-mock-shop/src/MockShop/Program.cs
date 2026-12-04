using UcpIntegrator.MockShop;
using UcpIntegrator.MockShop.Carts;
using UcpIntegrator.MockShop.Catalog;
using UcpIntegrator.MockShop.Customers;
using UcpIntegrator.MockShop.Orders;
using UcpIntegrator.MockShop.Payments;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMockShop(builder.Configuration);

var app = builder.Build();
app.MapHealthChecks("/alive");
app.MapHostedPaymentPage();
app.MapGroup("/api/v1")
    .AddEndpointFilter<ApiKeyFilter>()
    .MapCatalog()
    .MapCarts()
    .MapOrders()
    .MapPayments()
    .MapCustomers();

await app.RunAsync();

/// <summary>Entry point, public for <c>WebApplicationFactory</c>.</summary>
public partial class Program;
