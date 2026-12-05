namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

/// <param name="Cursor">Where the previous poll stopped; absent on the first poll.</param>
public sealed record PollOrderChangesInput(string? Cursor = null);
