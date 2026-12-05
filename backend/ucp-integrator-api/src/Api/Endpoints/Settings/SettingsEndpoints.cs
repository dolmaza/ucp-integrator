using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Endpoints.Settings.Contracts;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Shipping.Commands.SaveShippingRules;
using UcpIntegrator.Application.Shipping.Dtos;
using UcpIntegrator.Application.Shipping.Queries.GetShippingRules;
using UcpIntegrator.Application.Store.Commands.UpdateStoreSettings;
using UcpIntegrator.Application.Store.Dtos;
using UcpIntegrator.Application.Store.Queries.GetStoreSettings;

namespace UcpIntegrator.Api.Endpoints.Settings;

/// <summary>How the store presents itself to agents, what it needs from buyers, and its fallback shipping rules.</summary>
internal sealed class SettingsEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var store = app.MapGroup("/admin/store-settings").WithTags("Store settings");
        store.MapGet("/", async (IQueryHandler<GetStoreSettingsQuery, StoreSettingsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetStoreSettingsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetStoreSettings")
            .WithSummary("The store's profile and buyer-field requirements; defaults until first saved.")
            .Produces<StoreSettingsDto>();
        store.MapPut("/", async (UpdateStoreSettingsRequest request, ICommandHandler<UpdateStoreSettingsCommand, StoreSettingsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(
                    new UpdateStoreSettingsCommand(
                        request.Revision, request.Name, request.Currency, request.StorefrontUrl, request.TermsUrl, request.PrivacyUrl, request.BuyerFields),
                    ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("UpdateStoreSettings")
            .WithSummary("Save the store's profile and buyer-field requirements.")
            .Produces<StoreSettingsDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        var shipping = app.MapGroup("/admin/shipping-rules").WithTags("Shipping rules");
        shipping.MapGet("/", async (IQueryHandler<GetShippingRulesQuery, ShippingRulesDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetShippingRulesQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetShippingRules")
            .WithSummary("The fallback shipping rules used when the connector cannot quote fulfillment.")
            .Produces<ShippingRulesDto>();
        shipping.MapPut("/", async (SaveShippingRulesRequest request, ICommandHandler<SaveShippingRulesCommand, ShippingRulesDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new SaveShippingRulesCommand(request.Revision, request.Currency, request.Rates), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("SaveShippingRules")
            .WithSummary("Replace the fallback shipping rules.")
            .Produces<ShippingRulesDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
