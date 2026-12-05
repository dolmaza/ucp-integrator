using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Payments.Commands.UpdatePaymentSettings;
using UcpIntegrator.Application.Payments.Dtos;
using UcpIntegrator.Application.Payments.Queries.GetPaymentSettings;

namespace UcpIntegrator.Api.Endpoints.Payments;

/// <summary>Which payment paths agents are offered, and the saved-card guardrails (ADR-0005, ADR-0006). Changing them is for Admins only.</summary>
internal sealed class PaymentEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var payments = app.MapGroup("/admin/payments").WithTags("Payments");
        payments.MapGet("/", async (IQueryHandler<GetPaymentSettingsQuery, PaymentSettingsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetPaymentSettingsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetPaymentSettings")
            .WithSummary("The payment paths, whether each is switched on, carried by the connector and advertised, and the saved-card policy.")
            .Produces<PaymentSettingsDto>();
        payments.MapPut("/", async (UpdatePaymentSettingsCommand request, ICommandHandler<UpdatePaymentSettingsCommand, PaymentSettingsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(request, ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManagePayments)
            .WithName("UpdatePaymentSettings")
            .WithSummary("Save the payment settings. Turning saved cards on needs acceptLiability once.")
            .Produces<PaymentSettingsDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
