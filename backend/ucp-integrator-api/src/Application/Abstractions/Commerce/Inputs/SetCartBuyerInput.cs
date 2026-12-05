using UcpIntegrator.Application.Abstractions.Commerce.Models;

namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

public sealed record SetCartBuyerInput(string CartRef, BuyerIdentity Buyer);
