namespace UcpIntegrator.Application.Ucp.Models.Checkout;

public sealed record FulfillmentGroup(
    string Id, IReadOnlyList<string> LineItemIds, IReadOnlyList<FulfillmentOptionView> Options, string? SelectedOptionId);
