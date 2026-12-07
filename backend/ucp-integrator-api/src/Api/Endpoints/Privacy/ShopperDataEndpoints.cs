using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Privacy;
using UcpIntegrator.Application.Privacy;

namespace UcpIntegrator.Api.Endpoints.Privacy;

/// <summary>
/// A shopper's access or erasure request (security review L8). Both take the shopper in the body, not the address,
/// so a phone number never reaches an access log. Admins only, and each use is in the admin action log.
/// </summary>
internal sealed class ShopperDataEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var shoppers = app.MapGroup("/admin/shopper-data").WithTags("Privacy").RequireAuthorization(AuthorizationPolicies.RevealPersonalData);

        shoppers.MapPost("/export", async (ShopperRequest request, ICommandHandler<ExportShopperDataCommand, ShopperDataExport> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ExportShopperDataCommand(request.Phone, request.CustomerRef), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ExportShopperData")
            .WithSummary("Everything held for one shopper, found by phone number or customer reference, with personal data unmasked. Admins only.")
            .Produces<ShopperDataExport>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        shoppers.MapPost("/erase", async (ShopperRequest request, ICommandHandler<EraseShopperDataCommand, ShopperErasure> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new EraseShopperDataCommand(request.Phone, request.CustomerRef), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("EraseShopperData")
            .WithSummary("Removes what is held for one shopper: their links and tokens, sign-ins, order snapshots, webhook payloads and the sealed payloads of calls about them. It cannot be undone. Admins only.")
            .Produces<ShopperErasure>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}

/// <param name="Phone">The phone the shopper linked with, in international form.</param>
/// <param name="CustomerRef">The store's reference for the customer.</param>
public sealed record ShopperRequest(string? Phone, string? CustomerRef);
