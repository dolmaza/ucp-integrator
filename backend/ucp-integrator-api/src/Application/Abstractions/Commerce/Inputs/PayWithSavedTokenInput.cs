namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

public sealed record PayWithSavedTokenInput(string OrderRef, string TokenRef);
