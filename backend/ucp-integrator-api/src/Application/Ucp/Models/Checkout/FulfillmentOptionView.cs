using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Checkout;

public sealed record FulfillmentOptionView(string Id, string Title, IReadOnlyList<UcpTotal> Totals, DescriptionView? Description = null);
