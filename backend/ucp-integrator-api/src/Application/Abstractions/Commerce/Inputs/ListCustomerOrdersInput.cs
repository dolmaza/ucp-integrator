namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

public sealed record ListCustomerOrdersInput(string CustomerRef, string? Cursor = null, int PageSize = 20);
